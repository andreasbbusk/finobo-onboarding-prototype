using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Telemetry;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Auth;

/// <summary>
/// The session-issuing auth endpoints at the wire; the provider is scripted at the socket so
/// the real client runs. <c>PATCH</c>, registration and reset have their own classes.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthEndpointTests
{
    private const string LoginBody = """{"email":"kunde@finobo.dk","password":"super-secret"}""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_answers_the_account_and_the_session_it_issued()
    {
        await using var host = await AuthApiHost.StartAsync();

        var body = await PostAsync(host, "/auth/login", LoginBody, HttpStatusCode.OK);

        Assert.Equal(AuthApiHost.CallerId.ToString(), body.GetProperty("user").GetProperty("id").GetString());
        Assert.Equal(AuthApiHost.CallerEmail, body.GetProperty("user").GetProperty("email").GetString());
        Assert.Equal(
            host.Identity.IssuedAccessToken,
            body.GetProperty("session").GetProperty("accessToken").GetString());
        Assert.Equal(
            ScriptedNativeAuthentication.IssuedRefreshToken,
            body.GetProperty("session").GetProperty("refreshToken").GetString());

        Assert.Equal(["initiate", "challenge", "token"], host.Identity.Steps);
    }

    [Fact]
    public async Task Login_maps_refused_credentials_to_a_generic_401()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Identity.FailsAt = "token";

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/login", LoginBody);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(("unauthorized", "Invalid email or password"), await ErrorAsync(response));
    }

    [Theory]
    [MemberData(nameof(ProviderFailures))]
    public async Task Login_escalates_a_provider_failure_out_of_the_401_bucket(
        string _,
        int providerStatus,
        int expected,
        string expectedCode)
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Identity.FailsAt = "token";
        host.Identity.FailureStatus = (HttpStatusCode)providerStatus;

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/login", LoginBody);

        Assert.Equal(expected, (int)response.StatusCode);
        Assert.Equal(expectedCode, (await ErrorAsync(response)).Code);
    }

    public static TheoryData<string, int, int, string> ProviderFailures => new()
    {
        { "a provider rate limit", 429, 429, "too_many_requests" },
        { "a provider 5xx", 500, 502, "bad_gateway" },
        { "a provider 503", 503, 502, "bad_gateway" },
    };

    [Fact]
    public async Task Login_maps_an_unreachable_provider_to_502()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Identity.Unreachable = true;

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/login", LoginBody);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(("bad_gateway", "Auth provider failed: sign-in"), await ErrorAsync(response));
    }

    [Fact]
    public async Task Login_captures_the_funnel_event_against_the_account()
    {
        await using var host = await AuthApiHost.StartAsync();

        await PostAsync(host, "/auth/login", LoginBody, HttpStatusCode.OK);

        var captured = Assert.Single(host.Analytics.Captured);
        Assert.Equal(AnalyticsEvent.AuthLoggedIn, captured.Name);
        Assert.Equal(AuthApiHost.CallerId.ToString(), captured.DistinctId);
        Assert.Equal("password", captured.Properties?["method"]);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Accepted), MemberType = typeof(PlusAddressCases))]
    public async Task Login_provisions_an_account_whose_address_the_policy_accepts(string environment, string address)
    {
        await using var host = await AuthApiHost.StartAsync(environment);
        host.Identity.Username = address;

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/login", Credentials(address));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(address, Assert.Single(host.People.Provisioner.Provisioned).Contact.Email);
    }

    // The tenant's own sign-up is callable without this API, so login is where such an account is stopped.
    [Theory]
    [MemberData(nameof(PlusAddressCases.Refused), MemberType = typeof(PlusAddressCases))]
    public async Task Login_refuses_a_plus_address_account_before_a_person_row_or_a_session_exists(
        string environment,
        string address)
    {
        await using var host = await AuthApiHost.StartAsync(environment);
        host.Identity.Username = address;

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/login", Credentials(address));

        await PlusAddressCases.AssertRefusedAsync(response, environment);
        await AssertLeftNothingBehindAsync(host, response);
    }

    [Fact]
    public async Task Login_checks_the_address_the_token_names_rather_than_the_one_typed()
    {
        await using var host = await AuthApiHost.StartAsync(PlusAddressCases.Production);
        host.Identity.Username = PlusAddressCases.ForeignPlusAddress;

        using var response = await SendAsync(
            host, HttpMethod.Post, "/auth/login", Credentials(PlusAddressCases.PlainAddress));

        await PlusAddressCases.AssertRefusedAsync(response, PlusAddressCases.Production);
        await AssertLeftNothingBehindAsync(host, response);
    }

    [Fact]
    public async Task Login_checks_the_typed_address_when_the_token_names_none()
    {
        await using var host = await AuthApiHost.StartAsync(PlusAddressCases.Staging);
        host.Identity.Username = null;

        using var response = await SendAsync(
            host, HttpMethod.Post, "/auth/login", Credentials(PlusAddressCases.ForeignPlusAddress));

        await PlusAddressCases.AssertRefusedAsync(response, PlusAddressCases.Staging);
        await AssertLeftNothingBehindAsync(host, response);
    }

    [Fact]
    public async Task Refresh_answers_the_account_and_a_fresh_session()
    {
        await using var host = await AuthApiHost.StartAsync();

        var body = await PostAsync(
            host, "/auth/refresh", """{"refreshToken":"a-refresh-token"}""", HttpStatusCode.OK);

        Assert.Equal(AuthApiHost.CallerId.ToString(), body.GetProperty("user").GetProperty("id").GetString());
        Assert.Equal(
            ScriptedNativeAuthentication.IssuedRefreshToken,
            body.GetProperty("session").GetProperty("refreshToken").GetString());

        Assert.Equal(["token"], host.Identity.Steps);
    }

    // The web tier refreshes on every navigation and signs out on a 401, so an outage must not be one.
    [Theory]
    [InlineData("a refused token", 401, 401, "unauthorized")]
    [InlineData("a provider outage", 503, 502, "bad_gateway")]
    [InlineData("a provider rate limit", 429, 429, "too_many_requests")]
    public async Task Refresh_escalates_a_provider_failure_out_of_the_401_bucket(
        string _,
        int providerStatus,
        int expected,
        string expectedCode)
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Identity.FailsAt = "token";
        host.Identity.FailureStatus = (HttpStatusCode)providerStatus;

        using var response = await SendAsync(
            host, HttpMethod.Post, "/auth/refresh", """{"refreshToken":"a-refresh-token"}""");

        Assert.Equal(expected, (int)response.StatusCode);
        Assert.Equal(expectedCode, (await ErrorAsync(response)).Code);
    }

    [Fact]
    public async Task Me_publishes_the_id_and_the_email_and_nothing_else()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await host.Client.SendAsync(
            AuthApiHost.Authenticated(HttpMethod.Get, "/auth/me"), Cancellation);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["user"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(
            ["id", "email"],
            body.GetProperty("user").EnumerateObject().Select(property => property.Name));

        // The person row's address, not the token's preferred_username (D149).
        Assert.Equal(AuthApiHost.PersonRowEmail, body.GetProperty("user").GetProperty("email").GetString());
        Assert.Equal([AuthApiHost.CallerId], host.People.Contact.Asked);
    }

    [Theory]
    [InlineData("GET", "/auth/me", null, 200)]
    [InlineData("PATCH", "/auth/email", """{"email":"ny@finobo.dk"}""", 202)]
    [InlineData("POST", "/auth/signout/all", null, 204)]
    [InlineData("PATCH", "/auth/password", """{"password":"new-password-123","confirm":"new-password-123"}""", 200)]
    public async Task A_session_without_a_confirmed_phone_is_served(
        string method,
        string path,
        string? body,
        int expected)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await host.Client.SendAsync(
            AuthApiHost.Authenticated(new HttpMethod(method), path, body), Cancellation);

        Assert.Equal(expected, (int)response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "/auth/me", null)]
    [InlineData("POST", "/auth/signout/all", null)]
    [InlineData("PATCH", "/auth/email", """{"email":"ny@finobo.dk"}""")]
    [InlineData("PATCH", "/auth/password", """{"password":"new-password-123","confirm":"new-password-123"}""")]
    public async Task A_session_route_answers_401_without_a_token(string method, string path, string? body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await host.Client.SendAsync(
            AuthApiHost.Anonymous(new HttpMethod(method), path, body), Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Signing_out_all_revokes_every_session_at_the_provider()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await host.Client.SendAsync(
            AuthApiHost.Authenticated(HttpMethod.Post, "/auth/signout/all"), Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Equal([AuthApiHost.CallerId], host.Accounts.Revoked);
    }

    [Fact]
    public async Task Signing_out_all_answers_500_when_the_provider_refuses_to_revoke()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Accounts.Failure = new IdentityFailure(400, "Request_ResourceNotFound");

        using var response = await host.Client.SendAsync(
            AuthApiHost.Authenticated(HttpMethod.Post, "/auth/signout/all"), Cancellation);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Theory]
    [InlineData("POST", "/auth/login", LoginBody, AuthCredential.None)]
    [InlineData("POST", "/auth/refresh", """{"refreshToken":"a-refresh-token"}""", AuthCredential.None)]
    [InlineData("GET", "/auth/me", null, AuthCredential.Session)]
    [InlineData("POST", "/auth/signout/all", null, AuthCredential.Session)]
    public async Task No_auth_endpoint_sets_a_cookie(
        string method,
        string path,
        string? body,
        AuthCredential credential)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var request = AuthApiHost.Requesting(new HttpMethod(method), path, body, credential);
        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.DoesNotContain(
            "Set-Cookie",
            response.Headers.Select(header => header.Key),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A refused sign-in: no person row, no cookie, and neither token the tenant issued in the body.</summary>
    private static async Task AssertLeftNothingBehindAsync(AuthApiHost host, HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        Assert.NotNull(host.Identity.IssuedAccessToken);
        Assert.Empty(host.People.Provisioner.Provisioned);
        Assert.DoesNotContain(
            "Set-Cookie",
            response.Headers.Select(header => header.Key),
            StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(host.Identity.IssuedAccessToken, body, StringComparison.Ordinal);
        Assert.DoesNotContain(ScriptedNativeAuthentication.IssuedRefreshToken, body, StringComparison.Ordinal);
        Assert.Empty(host.Analytics.Captured);
    }

    private static string Credentials(string email) =>
        JsonSerializer.Serialize(new { email, password = "super-secret" });

    private static async Task<HttpResponseMessage> SendAsync(
        AuthApiHost host,
        HttpMethod method,
        string path,
        string? body) =>
        await host.Client.SendAsync(AuthApiHost.Anonymous(method, path, body), Cancellation);

    private static async Task<JsonElement> PostAsync(
        AuthApiHost host,
        string path,
        string body,
        HttpStatusCode expected)
    {
        using var response = await SendAsync(host, HttpMethod.Post, path, body);
        var payload = await BodyAsync(response);

        Assert.Equal(expected, response.StatusCode);

        return payload;
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.Clone();
    }

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        var error = (await BodyAsync(response)).GetProperty("error");

        return (error.GetProperty("code").GetString() ?? string.Empty,
                error.GetProperty("message").GetString() ?? string.Empty);
    }
}
