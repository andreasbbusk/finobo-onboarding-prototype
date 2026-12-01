using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using Xunit;

namespace FinoboPlatform.ContractTests.ServiceTokens;

/// <summary>
/// 401 precedes 400 for the service-token scheme, each case paired with the same request
/// carrying a valid token.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class ServiceTokenSchemeOrderingTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_body_that_fails_validation_answers_401_without_a_token()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, InvalidBody, presented: false);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", await CodeAsync(response));
    }

    [Fact]
    public async Task The_same_body_answers_400_with_a_token()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, InvalidBody, presented: true);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", await CodeAsync(response));
    }

    [Fact]
    public async Task A_body_the_framework_cannot_bind_answers_401_without_a_token()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, UnbindableBody, presented: false);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", await CodeAsync(response));
    }

    [Fact]
    public async Task The_same_unbindable_body_answers_400_with_a_token()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, UnbindableBody, presented: true);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", await CodeAsync(response));
    }

    [Fact]
    public async Task A_valid_body_with_a_token_reaches_the_handler()
    {
        await using var host = await StartAsync();

        using var response = await SendAsync(host, ValidBody, presented: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static HttpContent InvalidBody => JsonContent.Create(new { email = "not-an-email" });

    private static HttpContent ValidBody => JsonContent.Create(new { email = "kunde@finobo.dk" });

    private static HttpContent UnbindableBody => new StringContent("{", Encoding.UTF8, "application/json");

    private static Task<ServiceTokenProbeHost> StartAsync() =>
        ServiceTokenProbeHost.StartAsync(ServiceTokenProbeHost.Provisioned());

    private static async Task<HttpResponseMessage> SendAsync(
        ServiceTokenProbeHost host,
        HttpContent body,
        bool presented)
    {
        using var request = presented
            ? ServiceTokenProbeHost.Presenting(
                HttpMethod.Post,
                ServiceTokenProbes.BodyProbe,
                ServiceTokenProbeHost.HubspotSyncToken)
            : new HttpRequestMessage(HttpMethod.Post, ServiceTokenProbes.BodyProbe);

        request.Content = body;

        return await host.Client.SendAsync(request, Cancellation);
    }

    private static async Task<string> CodeAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.GetProperty("error").GetProperty("code").GetString() ?? string.Empty;
    }
}
