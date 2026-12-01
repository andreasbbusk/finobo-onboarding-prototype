using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using FinoboPlatform.Core.ServiceTokens;
using Xunit;

namespace FinoboPlatform.ContractTests.ServiceTokens;

/// <summary>
/// The service-token scheme end to end, with only the row store scripted. No production route
/// declares this credential, so these probes are its whole coverage.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class ServiceTokenSchemeTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_active_token_reaches_the_endpoint()
    {
        await using var host = await ServiceTokenProbeHost.StartAsync(ServiceTokenProbeHost.Provisioned());

        using var response = await SendAsync(
            host,
            ServiceTokenProbes.HubspotSyncProbe,
            ServiceTokenProbeHost.HubspotSyncToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic aHVic3BvdDpzeW5j")]
    [InlineData("bearer hubspot-sync-service-token")]
    [InlineData("Bearer ")]
    [InlineData("Bearer not-a-service-token")]
    public async Task Anything_but_an_active_token_is_401(string? authorization)
    {
        await using var host = await ServiceTokenProbeHost.StartAsync(ServiceTokenProbeHost.Provisioned());

        using var request = new HttpRequestMessage(HttpMethod.Get, ServiceTokenProbes.HubspotSyncProbe);
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        using var response = await host.Client.SendAsync(request, Cancellation);

        await AssertUnauthorizedAsync(response);
    }

    [Fact]
    public async Task An_expired_token_is_refused_without_being_stamped()
    {
        var repository = new ScriptedServiceTokenRepository().Holding(
            ServiceTokenPurpose.HubspotSync,
            ServiceTokenProbeHost.HubspotSyncToken,
            DateTimeOffset.UtcNow.AddMinutes(-1));
        await using var host = await ServiceTokenProbeHost.StartAsync(repository);

        using var response = await SendAsync(
            host,
            ServiceTokenProbes.HubspotSyncProbe,
            ServiceTokenProbeHost.HubspotSyncToken);

        await AssertUnauthorizedAsync(response);
        Assert.Empty(repository.Stamps);
    }

    [Fact]
    public async Task A_lookup_failure_fails_closed_rather_than_erroring()
    {
        var repository = ServiceTokenProbeHost.Provisioned();
        repository.LookupFailure = new InvalidOperationException("db down");
        await using var host = await ServiceTokenProbeHost.StartAsync(repository);

        using var response = await SendAsync(
            host,
            ServiceTokenProbes.HubspotSyncProbe,
            ServiceTokenProbeHost.HubspotSyncToken);

        await AssertUnauthorizedAsync(response);
    }

    [Fact]
    public async Task A_lookup_cancelled_without_the_caller_asking_still_fails_closed()
    {
        var repository = ServiceTokenProbeHost.Provisioned();
        repository.LookupFailure = new TaskCanceledException("Exception while reading from stream");
        await using var host = await ServiceTokenProbeHost.StartAsync(repository);

        using var response = await SendAsync(
            host,
            ServiceTokenProbes.HubspotSyncProbe,
            ServiceTokenProbeHost.HubspotSyncToken);

        await AssertUnauthorizedAsync(response);
    }

    [Fact]
    public async Task An_accepted_token_establishes_no_user_context()
    {
        await using var host = await ServiceTokenProbeHost.StartAsync(ServiceTokenProbeHost.Provisioned());

        using var response = await SendAsync(
            host,
            ServiceTokenProbes.HubspotSyncProbe,
            ServiceTokenProbeHost.HubspotSyncToken);

        Assert.Equal("anonymous", await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Fact]
    public async Task An_accepted_token_is_looked_up_by_hash_and_stamped()
    {
        var repository = ServiceTokenProbeHost.Provisioned();
        await using var host = await ServiceTokenProbeHost.StartAsync(repository);

        using var response = await SendAsync(
            host,
            ServiceTokenProbes.HubspotSyncProbe,
            ServiceTokenProbeHost.HubspotSyncToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var lookup = Assert.Single(repository.Lookups);
        Assert.Equal(ServiceTokenPurpose.HubspotSync, lookup.Purpose);
        Assert.Equal(ServiceTokenSecret.Hash(ServiceTokenProbeHost.HubspotSyncToken), lookup.Hash);
        Assert.Equal(ScriptedServiceTokenRepository.TokenId, Assert.Single(repository.Stamps));
    }

    [Fact]
    public async Task An_endpoint_that_declared_no_purpose_is_never_reached()
    {
        await using var host = await ServiceTokenProbeHost.StartAsync(ServiceTokenProbeHost.Provisioned());

        using var response = await SendAsync(
            host,
            ServiceTokenProbes.NoPurposeProbe,
            ServiceTokenProbeHost.HubspotSyncToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(
            """{"error":{"code":"internal_error","message":"Internal server error"}}""",
            await response.Content.ReadAsStringAsync(Cancellation));
    }

    private static Task<HttpResponseMessage> SendAsync(ServiceTokenProbeHost host, string path, string token)
    {
        using var request = ServiceTokenProbeHost.Presenting(HttpMethod.Get, path, token);

        return host.Client.SendAsync(request, Cancellation);
    }

    private static async Task AssertUnauthorizedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        // The same bare refusal for every reason, so the guard is not an oracle.
        Assert.Equal("unauthorized", error.GetProperty("code").GetString());
        Assert.Equal("Authentication required", error.GetProperty("message").GetString());
    }
}
