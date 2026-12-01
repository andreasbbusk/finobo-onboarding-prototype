using System.Net;
using System.Text.Json;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Household;

/// <summary>
/// <c>GET /household/invite?token=</c> against real Postgres: hash lookup, live-row
/// rules, and <c>has_login</c> from <c>auth_user_id</c>. The scripted wiring cannot
/// prove any of that — see
/// <c>FinoboPlatform.ContractTests.Modules.Household.HouseholdInviteWiringTests</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdInviteResolveTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_live_invite_without_a_login_returns_has_login_false_and_never_the_token()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var subject = await database.NewSubjectAsync(Cancellation);
        var rawToken = NewRawToken();
        await SetTokenHashAsync(subject.InviteId, rawToken);

        using var response = await ResolveAsync(host, rawToken);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = JsonDocument.Parse(body);
        Assert.False(payload.RootElement.GetProperty("has_login").GetBoolean());
        Assert.False(payload.RootElement.TryGetProperty("email", out _));
        Assert.DoesNotContain(rawToken, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_live_invite_for_an_invitee_with_a_login_returns_has_login_true()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var subject = await database.NewSubjectAsync(Cancellation);
        var loggedIn = await database.NewPersonAsync(Cancellation);
        var rawToken = NewRawToken();
        await PointInviteAtLoggedInPersonAsync(subject.InviteId, loggedIn.PersonId, rawToken);

        using var response = await ResolveAsync(host, rawToken);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        using var payload = JsonDocument.Parse(body);
        Assert.True(payload.RootElement.GetProperty("has_login").GetBoolean());
    }

    [Fact]
    public async Task An_unknown_token_is_404()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        await database.NewSubjectAsync(Cancellation);

        using var response = await ResolveAsync(host, NewRawToken());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task An_expired_invite_is_404()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var subject = await database.NewSubjectAsync(Cancellation);
        var rawToken = NewRawToken();
        var created = DateTime.UtcNow.AddDays(-2);
        await ExpireInviteAsync(subject.InviteId, rawToken, created);

        using var response = await ResolveAsync(host, rawToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_revoked_invite_is_404()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var subject = await database.NewSubjectAsync(Cancellation);
        var rawToken = NewRawToken();
        await RevokeInviteAsync(subject.InviteId, rawToken);

        using var response = await ResolveAsync(host, rawToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task An_accepted_invite_is_404()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var subject = await database.NewSubjectAsync(Cancellation);
        var rawToken = NewRawToken();
        await AcceptInviteAsync(subject.InviteId, rawToken);

        using var response = await ResolveAsync(host, rawToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private Task SetTokenHashAsync(Guid inviteId, string rawToken) =>
        database.ModifyAsServiceRole(
            context => context.HouseholdInvites
                .Where(row => row.Id == inviteId)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(row => row.TokenHash, ServiceTokenSecret.Hash(rawToken)),
                    Cancellation),
            Cancellation);

    private Task PointInviteAtLoggedInPersonAsync(Guid inviteId, Guid invitedPersonId, string rawToken) =>
        database.ModifyAsServiceRole(
            context => context.HouseholdInvites
                .Where(row => row.Id == inviteId)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(row => row.TokenHash, ServiceTokenSecret.Hash(rawToken))
                        .SetProperty(row => row.InvitedPersonId, invitedPersonId),
                    Cancellation),
            Cancellation);

    private Task ExpireInviteAsync(Guid inviteId, string rawToken, DateTime created) =>
        database.ModifyAsServiceRole(
            context => context.HouseholdInvites
                .Where(row => row.Id == inviteId)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(row => row.TokenHash, ServiceTokenSecret.Hash(rawToken))
                        .SetProperty(row => row.CreatedAt, created)
                        .SetProperty(row => row.ExpiresAt, created.Add(HouseholdFieldRules.InviteTtl)),
                    Cancellation),
            Cancellation);

    private Task RevokeInviteAsync(Guid inviteId, string rawToken) =>
        database.ModifyAsServiceRole(
            context => context.HouseholdInvites
                .Where(row => row.Id == inviteId)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(row => row.TokenHash, ServiceTokenSecret.Hash(rawToken))
                        .SetProperty(row => row.RevokedAt, DateTime.UtcNow),
                    Cancellation),
            Cancellation);

    private Task AcceptInviteAsync(Guid inviteId, string rawToken) =>
        database.ModifyAsServiceRole(
            context => context.HouseholdInvites
                .Where(row => row.Id == inviteId)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(row => row.TokenHash, ServiceTokenSecret.Hash(rawToken))
                        .SetProperty(row => row.AcceptedAt, DateTime.UtcNow),
                    Cancellation),
            Cancellation);

    /// <summary>Distinct per test: <c>token_hash</c> is unique across the shared fixture.</summary>
    private static string NewRawToken() => ServiceTokenSecret.Generate();

    private static Task<HttpResponseMessage> ResolveAsync(LiveOnboardingHost host, string token) =>
        host.Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/household/invite?token={token}"),
            Cancellation);
}
