using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using Microsoft.Extensions.DependencyInjection;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>The customer bearer scheme, which validates a token without asking the tenant.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthGuardTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    private static readonly Guid AnotherRegistration = Guid.Parse("9c4b2e17-58da-4f60-8b3e-2a7c9d10f4e6");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bearer")]
    [InlineData("Bearer   ")]
    [InlineData("bearer lower-case")]
    [InlineData("Basic dXNlcjpwYXNz")]
    public async Task A_request_without_a_bearer_token_is_401_and_never_reaches_the_provider(string? header)
    {
        await using var host = await AuthProbeHost.StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, AuthProbes.CallerProbe);
        if (header is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", header);
        }

        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(("unauthorized", "Authentication required"), await ErrorAsync(response));
        Assert.Equal(0, host.Outbound.Count);
    }

    [Theory]
    [MemberData(nameof(RefusedTokens))]
    public async Task A_token_the_scheme_cannot_validate_is_401(string _, string token)
    {
        await using var host = await AuthProbeHost.StartAsync();

        using var response = await SendAsync(host, AuthProbes.CallerProbe, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(("unauthorized", "Authentication required"), await ErrorAsync(response));
    }

    /// <summary>One row per check the scheme performs; each token differs from an accepted one in exactly one respect.</summary>
    public static TheoryData<string, string> RefusedTokens
    {
        get
        {
            var tenant = SyntheticCustomers.Tenant;
            using var elsewhere = new SyntheticTenant(
                Guid.Parse("11112222-3333-4444-5555-666677778888"),
                tenant.ClientId);

            return new TheoryData<string, string>
            {
                { "nothing signed", "not-a-token" },
                { "another tenant's key signed it", elsewhere.Mint(AuthProbeHost.CallerId) },
                {
                    "this tenant signed it for another issuer",
                    tenant.Mint(AuthProbeHost.CallerId, issuer: "https://someone.else.example/v2.0")
                },
                {
                    "this tenant signed it for another registration",
                    tenant.Mint(AuthProbeHost.CallerId, audience: AnotherRegistration.ToString())
                },
                {
                    "it expired",
                    tenant.Mint(AuthProbeHost.CallerId, expires: DateTime.UtcNow.AddMinutes(-5))
                },
                { "it carries neither a scope nor a role", tenant.Mint(AuthProbeHost.CallerId, scope: null) },
            };
        }
    }

    [Fact]
    public async Task A_refused_token_stays_out_of_Sentry()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartCapturingHostAsync(transport);

        using var response = await SendAsync(host, AuthProbes.CallerProbe, "not-a-token");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(transport.Envelopes("event"));
    }

    [Fact]
    public async Task An_accepted_token_establishes_the_caller_for_the_handler()
    {
        await using var host = await AuthProbeHost.StartAsync();

        using var response = await SendAuthenticatedAsync(host, AuthProbes.CallerProbe);
        var caller = await response.Content.ReadFromJsonAsync<CallerView>(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            new CallerView(AuthProbeHost.CallerId, AuthProbeHost.CallerEmail, AuthProbeHost.BearerToken),
            caller);
    }

    [Fact]
    public async Task An_authenticated_request_asks_the_auth_provider_nothing()
    {
        await using var host = await AuthProbeHost.StartAsync();

        using var response = await SendAuthenticatedAsync(host, AuthProbes.CallerProbe);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, host.Outbound.Count);
    }

    [Fact]
    public async Task An_unguarded_route_sees_an_unauthenticated_context()
    {
        await using var host = await AuthProbeHost.StartAsync();

        using var response = await host.Client.GetAsync(AuthProbes.AnonymousProbe, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("anonymous", await response.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal(0, host.Outbound.Count);
    }

    [Fact]
    public async Task A_token_presented_to_an_unguarded_route_establishes_nobody()
    {
        await using var host = await AuthProbeHost.StartAsync();

        using var request = AuthProbeHost.Authenticated(HttpMethod.Get, AuthProbes.AnonymousProbe);
        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal("anonymous", await response.Content.ReadAsStringAsync(Cancellation));
    }

    private static async Task<HttpResponseMessage> SendAuthenticatedAsync(AuthProbeHost host, string path)
    {
        using var request = AuthProbeHost.Authenticated(HttpMethod.Get, path);

        return await host.Client.SendAsync(request, Cancellation);
    }

    private static async Task<HttpResponseMessage> SendAsync(AuthProbeHost host, string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");

        return await host.Client.SendAsync(request, Cancellation);
    }

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        return (error.GetProperty("code").GetString() ?? string.Empty,
                error.GetProperty("message").GetString() ?? string.Empty);
    }

    private static Task<AuthProbeHost> StartCapturingHostAsync(CapturingSentryTransport transport) =>
        AuthProbeHost.StartAsync(
            environmentName: "Staging",
            configure: builder => CapturingOtlpHandler.CaptureExports(builder.Services).Configure<SentryAspNetCoreOptions>(options =>
            {
                options.Dsn = TestDsn;
                options.Transport = transport;
                options.AutoSessionTracking = false;
            }));
}
