using System.Net;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.EntraMailRouter.OtpSend;
using Microsoft.Extensions.DependencyInjection;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.Telemetry;

/// <summary>
/// What the router sends Sentry's SDK: one issue for a code it could not mail, tagged as the router and
/// redacted, and none for a recipient over the cap.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class EntraMailRouterSentryTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    private const string AnotherAddress = "someone.else@example.com";

    private static readonly Guid OurTenant = SyntheticAuthenticationEvents.Tenant.TenantId;

    [Fact]
    public async Task Raises_one_issue_tagged_as_the_router_for_a_code_it_could_not_mail()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartAsync(transport, ScriptedResendHandler.Refusing(HttpStatusCode.UnprocessableEntity));

        Assert.Equal(HttpStatusCode.BadGateway, await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant)));
        await FlushAsync(host);

        var issue = Assert.Single(transport.Envelopes("event"));
        Assert.Contains(OtpSendHandler.NotMailedIssueTitle, issue, StringComparison.Ordinal);
        Assert.Contains("\"service\":\"entra-mail-router\"", issue, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ships_neither_the_address_nor_the_code_with_the_issue()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartAsync(transport, ScriptedResendHandler.Refusing(HttpStatusCode.UnprocessableEntity));

        await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));
        await FlushAsync(host);

        var issue = Assert.Single(transport.Envelopes("event"));

        // The accepted callout's line rides along as a breadcrumb, so the request's log lines were in the event.
        Assert.Contains(OtpSendCalloutSamples.CorrelationId, issue, StringComparison.Ordinal);
        Assert.DoesNotContain(OtpSendCalloutSamples.Address, issue, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(OtpSendCalloutSamples.Code, issue, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Raises_no_issue_for_a_recipient_over_the_cap()
    {
        // Resend accepts the five sends and refuses the next, so the same hub shows it catches an issue.
        var sends = 0;
        var resend = new ScriptedResendHandler(_ => Task.FromResult(
            ++sends <= 5
                ? ScriptedResendHandler.Response(HttpStatusCode.OK, ScriptedResendHandler.Accepted)
                : ScriptedResendHandler.Response(HttpStatusCode.UnprocessableEntity, "{}")));
        var transport = new CapturingSentryTransport();
        await using var host = await StartAsync(transport, resend);

        for (var send = 0; send < 5; send++)
        {
            await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant)));
        Assert.Equal(
            HttpStatusCode.BadGateway,
            await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant, address: AnotherAddress)));
        await FlushAsync(host);

        Assert.Single(transport.Envelopes("event"));
    }

    private static Task<EntraMailRouterHost> StartAsync(CapturingSentryTransport transport, ScriptedResendHandler resend) =>
        EntraMailRouterHost.StartAsync(
            resend: resend,
            configure: builder => CapturingOtlpHandler.CaptureExports(builder.Services).Configure<SentryAspNetCoreOptions>(options =>
            {
                options.Dsn = TestDsn;
                options.Transport = transport;
                options.AutoSessionTracking = false;
            }));

    private static Task FlushAsync(EntraMailRouterHost host) =>
        host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));
}
