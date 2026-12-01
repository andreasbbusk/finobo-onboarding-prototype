using System.Net;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.EntraMailRouter;
using FinoboPlatform.EntraMailRouter.Authentication;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.Authentication;

/// <summary>Who may post a callout: a token the customer tenant signed for the registration, obtained by the service.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthenticationEventsCallerTests
{
    private static readonly string AnotherApp = Guid.Parse("c3d8e1f5-4a27-4b90-9e6c-2f5a8d1b7e43").ToString();

    /// <summary>One row per scheme check; each token differs from an accepted one in exactly one respect.</summary>
    public static TheoryData<string, string?> UnauthenticatedCallouts
    {
        get
        {
            var tenant = SyntheticAuthenticationEvents.Tenant;
            using var elsewhere = new SyntheticTenant(Guid.Parse("8e2b4f60-1d93-4c7a-b5e8-0a6f3c9d2e17"), tenant.ClientId);

            return new TheoryData<string, string?>
            {
                { "no token at all", null },
                { "another key signed it", SignedBy(elsewhere, tenant.Issuer) },
                { "it names another issuer", SyntheticAuthenticationEvents.ServiceToken(issuer: "https://someone.else.example/v2.0") },
                { "it is for another registration", SyntheticAuthenticationEvents.ServiceToken(audience: AnotherApp) },
            };
        }
    }

    /// <summary>Valid tokens for the registration that the service did not obtain.</summary>
    public static TheoryData<string, string> ForbiddenCallouts =>
        new()
        {
            { "another app obtained it", SyntheticAuthenticationEvents.TokenObtainedBy(AuthenticationEventsCaller.AuthorizedPartyClaim, AnotherApp) },
            { "another app obtained it, v1", SyntheticAuthenticationEvents.TokenObtainedBy(AuthenticationEventsCaller.AppIdClaim, AnotherApp) },
            { "it names the service under another claim", SyntheticAuthenticationEvents.TokenObtainedBy("oid", AuthenticationEventsCaller.ServiceAppId) },
        };

    /// <summary>The audience and caller spellings the service may use.</summary>
    public static TheoryData<string, string> AcceptedCallouts =>
        new()
        {
            { "a v2 token for the client id", SyntheticAuthenticationEvents.ServiceToken() },
            { "a token for the App ID URI", SyntheticAuthenticationEvents.ServiceToken(audience: SyntheticAuthenticationEvents.AppIdUri) },
            { "a v1 token naming the service as appid", SyntheticAuthenticationEvents.TokenObtainedBy(AuthenticationEventsCaller.AppIdClaim, AuthenticationEventsCaller.ServiceAppId) },
        };

    [Theory]
    [MemberData(nameof(AcceptedCallouts))]
    public async Task Accepts_a_callout_the_service_sent(string because, string token)
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        using var response = await host.PostCalloutAsync(Body(), token);

        Assert.True(response.StatusCode == HttpStatusCode.OK, because);
        Assert.Single(host.Resend.Calls);
    }

    [Theory]
    [MemberData(nameof(UnauthenticatedCallouts))]
    public async Task Answers_401_to_a_token_the_scheme_refuses(string because, string? token)
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        using var response = await host.PostCalloutAsync(Body(), token);

        Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, because);
        Assert.Empty(host.Resend.Calls);
    }

    [Theory]
    [MemberData(nameof(ForbiddenCallouts))]
    public async Task Answers_403_to_a_token_the_service_did_not_obtain(string because, string token)
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        using var response = await host.PostCalloutAsync(Body(), token);

        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, because);
        Assert.Empty(host.Resend.Calls);
    }

    [Fact]
    public async Task Answers_health_without_a_token()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        using var response = await host.Client.GetAsync(EntraMailRouterStartup.HealthRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static string Body() => OtpSendCalloutSamples.Body(SyntheticAuthenticationEvents.Tenant.TenantId);

    private static string SignedBy(SyntheticTenant tenant, string issuer) =>
        tenant.Mint(
            Guid.NewGuid(),
            issuer: issuer,
            scope: null,
            additionalClaims: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [AuthenticationEventsCaller.AuthorizedPartyClaim] = AuthenticationEventsCaller.ServiceAppId,
            });
}
