using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using FinoboPlatform.Core.Auth;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>The revocation floor through the real scheme and policies, with tokens differing only in <c>iat</c>.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class RevocationFloorTests
{
    private static readonly DateTimeOffset Revoked = new(2026, 9, 9, 11, 13, 12, 668, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_unrevoked_account_reaches_the_endpoint()
    {
        await using var host = await AuthProbeHost.StartAsync();

        using var response = await host.Client.SendAsync(
            AuthProbeHost.Authenticated(HttpMethod.Get, AuthProbes.CallerProbe), Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AuthProbeHost.CallerId, Assert.Single(host.Floor.Asked));
    }

    [Fact]
    public async Task A_token_issued_before_the_floor_is_401()
    {
        await using var host = await AuthProbeHost.StartAsync();
        host.Floor.Floor = RevocationFloor.From(Revoked);

        using var response = await host.Client.SendAsync(
            AuthProbeHost.Presenting(HttpMethod.Get, AuthProbes.CallerProbe, IssuedAt(Revoked, seconds: -1)),
            Cancellation);

        await AssertUnauthorizedAsync(response);
    }

    [Fact]
    public async Task A_token_issued_after_the_floor_reaches_the_endpoint()
    {
        await using var host = await AuthProbeHost.StartAsync();
        host.Floor.Floor = RevocationFloor.From(Revoked);

        using var response = await host.Client.SendAsync(
            AuthProbeHost.Presenting(HttpMethod.Get, AuthProbes.CallerProbe, IssuedAt(Revoked, seconds: 1)),
            Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // A password change raises the floor just before re-signing the caller in.
    [Fact]
    public async Task A_session_issued_in_the_same_second_as_the_revocation_survives_it()
    {
        await using var host = await AuthProbeHost.StartAsync();
        host.Floor.Floor = RevocationFloor.From(Revoked);

        using var response = await host.Client.SendAsync(
            AuthProbeHost.Presenting(HttpMethod.Get, AuthProbes.CallerProbe, IssuedAt(Revoked, seconds: 0)),
            Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Fails closed; the paired test below shows the same token passes with no floor set.
    [Fact]
    public async Task An_undated_token_is_refused_by_a_floor_that_has_been_set()
    {
        await using var host = await AuthProbeHost.StartAsync();
        host.Floor.Floor = RevocationFloor.From(Revoked);

        using var response = await host.Client.SendAsync(
            AuthProbeHost.Presenting(
                HttpMethod.Get,
                AuthProbes.CallerProbe,
                SyntheticCustomers.UndatedTokenFor(AuthProbeHost.CallerId, AuthProbeHost.CallerEmail)),
            Cancellation);

        await AssertUnauthorizedAsync(response);
        Assert.Equal(AuthProbeHost.CallerId, Assert.Single(host.Floor.Asked));
    }

    [Fact]
    public async Task An_undated_token_reaches_the_endpoint_when_no_floor_is_set()
    {
        await using var host = await AuthProbeHost.StartAsync();

        using var response = await host.Client.SendAsync(
            AuthProbeHost.Presenting(
                HttpMethod.Get,
                AuthProbes.CallerProbe,
                SyntheticCustomers.UndatedTokenFor(AuthProbeHost.CallerId, AuthProbeHost.CallerEmail)),
            Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task An_anonymous_caller_is_still_401_rather_than_403()
    {
        await using var host = await AuthProbeHost.StartAsync();
        host.Floor.Floor = RevocationFloor.From(Revoked);

        using var response = await host.Client.GetAsync(AuthProbes.CallerProbe, Cancellation);

        await AssertUnauthorizedAsync(response);
        Assert.Empty(host.Floor.Asked);
    }

    /// <summary>A token whose corrected issuance sits <paramref name="seconds"/> from the floor.</summary>
    private static string IssuedAt(DateTimeOffset revoked, int seconds) =>
        SyntheticCustomers.TokenFor(
            AuthProbeHost.CallerId,
            AuthProbeHost.CallerEmail,
            (RevocationFloor.From(revoked) - RevocationFloor.IssuanceBackdate + TimeSpan.FromSeconds(seconds))
                .UtcDateTime);

    private static async Task AssertUnauthorizedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        // Indistinguishable from an absent token.
        Assert.Equal("unauthorized", error.GetProperty("code").GetString());
        Assert.Equal("Authentication required", error.GetProperty("message").GetString());
    }
}
