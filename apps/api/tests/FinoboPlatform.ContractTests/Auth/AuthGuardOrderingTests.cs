using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>
/// 401 precedes 400: a guard written as an endpoint filter runs after binding and tells an
/// unauthenticated caller which fields the body needs. Each case is paired with the same request
/// carrying a valid token.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthGuardOrderingTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_body_that_fails_validation_answers_401_without_a_token()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, InvalidBody, authenticated: false);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", await CodeAsync(response));
    }

    [Fact]
    public async Task The_same_body_answers_400_with_a_token()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, InvalidBody, authenticated: true);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", await CodeAsync(response));
    }

    [Fact]
    public async Task A_body_the_framework_cannot_bind_answers_401_without_a_token()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, UnbindableBody, authenticated: false);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", await CodeAsync(response));
    }

    [Fact]
    public async Task The_same_unbindable_body_answers_400_with_a_token()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, UnbindableBody, authenticated: true);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", await CodeAsync(response));
    }

    [Fact]
    public async Task A_valid_body_with_a_token_reaches_the_handler()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, ValidBody, authenticated: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static HttpContent InvalidBody => JsonContent.Create(new { email = "not-an-email" });

    private static HttpContent ValidBody => JsonContent.Create(new { email = "kunde@finobo.dk" });

    private static HttpContent UnbindableBody => new StringContent("{", Encoding.UTF8, "application/json");

    private static Task<AuthProbeHost> StartAsync() => AuthProbeHost.StartAsync();

    private static async Task<HttpResponseMessage> SendAsync(
        AuthProbeHost host,
        HttpContent body,
        bool authenticated)
    {
        using var request = authenticated
            ? AuthProbeHost.Authenticated(HttpMethod.Post, AuthProbes.BodyProbe)
            : new HttpRequestMessage(HttpMethod.Post, AuthProbes.BodyProbe);

        request.Content = body;

        return await host.Client.SendAsync(request, Cancellation);
    }

    private static async Task<string> CodeAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.GetProperty("error").GetProperty("code").GetString() ?? string.Empty;
    }
}
