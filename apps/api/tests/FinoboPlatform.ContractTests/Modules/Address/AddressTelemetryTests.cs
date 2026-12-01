using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Address;

/// <summary>What a call Raadtilbolig did not answer leaves in Sentry, through the real request path: an Issue only when the failure is ours.</summary>
// Builds a host, and building one replaces the Sentry SDK's process-global hub.
[Collection(PlatformHostSuite.Name)]
public sealed class AddressTelemetryTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_search_the_provider_timed_out_on_is_a_502_with_no_issue()
    {
        var (answer, events) = await SearchFailingWithAsync(new AddressProviderFailure(AddressProviderFailureKind.Timeout));

        Assert.Equal((HttpStatusCode.BadGateway, "bad_gateway", "Address search failed"), answer);
        Assert.Empty(events);
    }

    [Fact]
    public async Task A_search_the_provider_refused_is_a_502_with_an_issue()
    {
        var (answer, events) = await SearchFailingWithAsync(new AddressProviderFailure(AddressProviderFailureKind.Http) { Status = 401 });

        Assert.Equal((HttpStatusCode.BadGateway, "bad_gateway", "Address search failed"), answer);
        Assert.Single(events);
    }

    [Fact]
    public async Task A_lookup_issue_keeps_the_slug_and_carries_the_failure_line_as_a_breadcrumb()
    {
        var sentry = new CapturingSentryTransport();

        // The real client, unconfigured, so the lookup fails as not_configured and the real reporter raises the Issue.
        await using var host = await AddressApiHost.StartAsync(services =>
        {
            Capture(services, sentry);
            services.AddPlatformRaadtilbolig(new RaadtilboligOptions());
            services.RemoveAll<IIssueReporter>();
            services.AddPlatformIssueReporting();
        });

        using var response = await host.Client.SendAsync(
            AddressApiHost.Post("/address/enrich", $$"""{"slug":"{{AddressSamples.Slug}}","displayLabel":"Njalsgade 21, 2300 København S"}"""),
            Cancellation);
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        var issue = sentry.Item("event");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AddressSamples.Slug, issue.GetProperty("extra").GetProperty("slug").GetString());
        Assert.Contains(
            issue.GetProperty("breadcrumbs").EnumerateArray(),
            crumb => crumb.GetProperty("message").GetString()?.EndsWith($" for {AddressSamples.Slug}", StringComparison.Ordinal) == true);
    }

    /// <returns>The answer the client got, and the error events Sentry received.</returns>
    private static async Task<((HttpStatusCode, string?, string?) Answer, IReadOnlyList<string> Events)> SearchFailingWithAsync(
        AddressProviderFailure failure)
    {
        var sentry = new CapturingSentryTransport();
        await using var host = await AddressApiHost.StartAsync(services => Capture(services, sentry));
        host.Provider.Suggestions = AddressProviderResults.Failed<IReadOnlyList<AddressSuggestion>>(failure);

        using var response = await host.Client.GetAsync(new Uri("/address/search?query=njalsgade", UriKind.Relative), Cancellation);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = body.RootElement.GetProperty("error");
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        return ((response.StatusCode, error.GetProperty("code").GetString(), error.GetProperty("message").GetString()), sentry.Envelopes("event"));
    }

    private static void Capture(IServiceCollection services, CapturingSentryTransport sentry) =>
        CapturingOtlpHandler.CaptureExports(services).Configure<SentryAspNetCoreOptions>(options =>
        {
            options.Dsn = TestDsn;
            options.Transport = sentry;
            options.AutoSessionTracking = false;
        });
}
