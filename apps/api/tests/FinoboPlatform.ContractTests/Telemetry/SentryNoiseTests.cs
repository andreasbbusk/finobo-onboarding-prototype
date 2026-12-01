using System.Net;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

/// <summary>
/// What Sentry leaves out: framework breadcrumbs, the assembly list, runtime snapshots and scope tags.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class SentryNoiseTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    private const string RequestLogCategory = "FinoboPlatform.Api.Telemetry.Logging.RequestLoggingMiddleware";

    private static readonly string[] KeptContexts = ["app", "device", "os", "runtime", "trace"];

    [Theory]
    [InlineData("Microsoft.AspNetCore.Hosting.Diagnostics", BreadcrumbLevel.Info)]
    [InlineData("Microsoft.AspNetCore.Routing.EndpointMiddleware", BreadcrumbLevel.Debug)]
    [InlineData("System.Net.Http.HttpClient.RaadtilboligTransport.ClientHandler", BreadcrumbLevel.Info)]
    public void Drops_a_framework_breadcrumb_below_warning(string category, BreadcrumbLevel level)
    {
        Assert.Null(FrameworkBreadcrumbFilter.Filter(new Breadcrumb("probe", "default", category: category, level: level)));
    }

    [Theory]
    [InlineData("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", BreadcrumbLevel.Warning)]
    [InlineData("System.Net.Http.HttpClient.RaadtilboligTransport.ClientHandler", BreadcrumbLevel.Error)]
    [InlineData(RequestLogCategory, BreadcrumbLevel.Info)]
    [InlineData("Polly", BreadcrumbLevel.Info)]
    [InlineData("http", BreadcrumbLevel.Info)]
    [InlineData(null, BreadcrumbLevel.Info)]
    public void Keeps_our_own_breadcrumbs_and_any_framework_warning(string? category, BreadcrumbLevel level)
    {
        var breadcrumb = new Breadcrumb("probe", "default", category: category, level: level);

        Assert.Same(breadcrumb, FrameworkBreadcrumbFilter.Filter(breadcrumb));
    }

    [Fact]
    public async Task Keeps_the_request_log_and_drops_the_framework_routine_in_an_issue()
    {
        var errorEvent = await ProvokeErrorEventAsync();

        Assert.Contains($"\"category\":\"{RequestLogCategory}\"", errorEvent, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "\"category\":\"Microsoft.AspNetCore.Hosting.Diagnostics\"",
            errorEvent,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Strips_the_assembly_list_and_runtime_snapshots_from_an_issue()
    {
        var errorEvent = await ProvokeErrorEventAsync();

        Assert.DoesNotContain("\"modules\"", errorEvent, StringComparison.Ordinal);
        Assert.All(RuntimeContextFilter.DroppedContexts, name =>
            Assert.DoesNotContain($"\"{name}\"", errorEvent, StringComparison.Ordinal));
        Assert.All(KeptContexts, name => Assert.Contains($"\"{name}\"", errorEvent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Drops_the_scope_tags_no_issue_is_read_by()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartCapturingHostAsync(transport);
        var hub = host.Services.GetRequiredService<IHub>();

        hub.CaptureMessage("tag probe", scope =>
        {
            foreach (var tag in PlatformSentryOptions.DroppedTags.Append("RequestId").Append("SecurityLevel"))
            {
                scope.SetTag(tag, "probe-value");
            }
        });
        await hub.FlushAsync(TimeSpan.FromSeconds(5));

        var messageEvent = Assert.Single(transport.Envelopes("event"));
        Assert.Contains("\"RequestId\":\"probe-value\"", messageEvent, StringComparison.Ordinal);
        Assert.Contains("\"SecurityLevel\":\"probe-value\"", messageEvent, StringComparison.Ordinal);
        Assert.All(PlatformSentryOptions.DroppedTags, tag =>
            Assert.DoesNotContain($"\"{tag}\":", messageEvent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null, "staging")]
    [InlineData("local", "local")]
    public async Task Reports_the_configured_environment_over_the_host_name(string? configured, string expected)
    {
        var settings = configured is null
            ? null
            : new Dictionary<string, string?> { ["Sentry:Environment"] = configured };
        var transport = new CapturingSentryTransport();
        await using var host = await StartCapturingHostAsync(transport, settings);
        var hub = host.Services.GetRequiredService<IHub>();

        hub.CaptureMessage("environment probe");
        await hub.FlushAsync(TimeSpan.FromSeconds(5));

        var messageEvent = Assert.Single(transport.Envelopes("event"));
        Assert.Contains($"\"environment\":\"{expected}\"", messageEvent, StringComparison.Ordinal);
    }

    private static async Task<string> ProvokeErrorEventAsync()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartCapturingHostAsync(transport);

        using var response = await host.Client.GetAsync(
            PlatformTestHost.ThrowingProbe + "?email=probe",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        return Assert.Single(transport.Envelopes("event"));
    }

    private static Task<PlatformTestHost> StartCapturingHostAsync(
        CapturingSentryTransport transport,
        IDictionary<string, string?>? settings = null) =>
        PlatformTestHost.StartAsync(
            settings,
            environmentName: "Staging",
            configure: builder => CapturingOtlpHandler.CaptureExports(builder.Services).Configure<SentryAspNetCoreOptions>(options =>
            {
                options.Dsn = TestDsn;
                options.Transport = transport;
                options.AutoSessionTracking = false;
            }));
}
