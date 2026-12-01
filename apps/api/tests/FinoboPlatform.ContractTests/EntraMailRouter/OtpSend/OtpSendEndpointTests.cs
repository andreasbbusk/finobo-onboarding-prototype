using System.Net;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.OtpSend;

/// <summary>What the router answers an authenticated callout, which Entra checks byte for byte, and how it fails.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OtpSendEndpointTests
{
    private const string ContinueBody =
        """{"data":{"@odata.type":"microsoft.graph.OnOtpSendResponseData","actions":[{"@odata.type":"microsoft.graph.OtpSend.continueWithDefaultBehavior"}]}}""";

    private static readonly Guid OurTenant = SyntheticAuthenticationEvents.Tenant.TenantId;

    /// <summary>Bounds a send that should have hit its deadline, so a hang fails instead of stalling the suite.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Answers_the_continue_action_as_json_once_the_mail_is_sent()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        using var response = await host.PostCalloutAsync(OtpSendCalloutSamples.Body(OurTenant), SyntheticAuthenticationEvents.ServiceToken());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Exact: Entra answers 1003006 to any other content type.
        Assert.Equal("application/json", response.Content.Headers.ContentType?.ToString());
        Assert.Equal(ContinueBody, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Single(host.Resend.Calls);
    }

    [Theory]
    [InlineData(OtpSendCalloutSamples.DocumentedCodeKey)]
    [InlineData("onetimecode")]
    public async Task Binds_the_code_under_either_spelling(string codeKey)
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        var status = await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant, codeKey));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(OtpSendCalloutSamples.Code, Assert.Single(host.Resend.Calls).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_a_callout_without_a_code()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        var status = await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant, code: null));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Empty(host.Resend.Calls);
    }

    // The idempotency key is built on it, so a callout without one cannot be mailed safely.
    [Fact]
    public async Task Refuses_a_callout_without_a_correlation_id()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        var status = await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant, correlationId: null));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Empty(host.Resend.Calls);
    }

    [Fact]
    public async Task Refuses_a_callout_from_another_tenant()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        var status = await host.PostAcceptedCalloutAsync(
            OtpSendCalloutSamples.Body(Guid.Parse("f0e1d2c3-b4a5-4968-8776-5a4b3c2d1e0f")));

        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Empty(host.Resend.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Answers_502_when_resend_refuses_the_mail(HttpStatusCode refusal)
    {
        await using var host = await EntraMailRouterHost.StartAsync(resend: ScriptedResendHandler.Refusing(refusal));

        var status = await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));

        Assert.Equal(HttpStatusCode.BadGateway, status);
        Assert.Single(host.Resend.Calls);
    }

    [Fact]
    public async Task Answers_502_when_resend_cannot_be_reached()
    {
        await using var host = await EntraMailRouterHost.StartAsync(resend: ScriptedResendHandler.Unreachable());

        Assert.Equal(HttpStatusCode.BadGateway, await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant)));
    }

    [Fact]
    public async Task Answers_502_when_resend_outlasts_the_configured_timeout()
    {
        var settings = SyntheticAuthenticationEvents.Settings();
        settings["Resend:Timeout"] = "00:00:00.050";
        await using var host = await EntraMailRouterHost.StartAsync(settings, ScriptedResendHandler.Stalling());

        var status = await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant))
            .WaitAsync(Guard, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadGateway, status);
    }

    // The stall answers at five seconds, so only a default shorter than that, and so not the API's, ends it as a 502.
    [Fact]
    public async Task Answers_502_when_resend_outlasts_the_routers_own_default_timeout()
    {
        await using var host = await EntraMailRouterHost.StartAsync(resend: ScriptedResendHandler.Stalling());

        var status = await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant))
            .WaitAsync(Guard, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadGateway, status);
    }
}
