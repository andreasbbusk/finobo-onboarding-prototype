using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using HouseholdInvite = FinoboPlatform.Infrastructure.Persistence.Entities.HouseholdInvite;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The single-row CHECKs on <c>platform.household_invite</c>. Policy isolation covers
/// the select; this is the write half of "the stored token is a hash, and a row
/// cannot be nonsense".
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdInviteInvariantTests(PlatformDatabaseFixture database)
{
    private const string CheckViolation = "23514";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_token_hash_that_is_not_sha256_hex_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => InsertInviteAsync(subject, invite => invite.TokenHash = "not-a-hash"));

        Assert.Equal(CheckViolation, SqlStateOf(refusal));
    }

    [Fact]
    public async Task An_invite_to_the_sender_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => InsertInviteAsync(subject, invite => invite.InvitedPersonId = subject.PersonId));

        Assert.Equal(CheckViolation, SqlStateOf(refusal));
    }

    [Fact]
    public async Task An_invite_that_is_accepted_and_revoked_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var now = DateTime.UtcNow;

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => InsertInviteAsync(subject, invite =>
            {
                invite.AcceptedAt = now;
                invite.RevokedAt = now;
            }));

        Assert.Equal(CheckViolation, SqlStateOf(refusal));
    }

    [Fact]
    public async Task An_expiry_before_created_at_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var createdAt = DateTime.UtcNow;

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => InsertInviteAsync(subject, invite =>
            {
                invite.CreatedAt = createdAt;
                invite.ExpiresAt = createdAt.AddSeconds(-1);
            }));

        Assert.Equal(CheckViolation, SqlStateOf(refusal));
    }

    private Task InsertInviteAsync(PlatformSubject subject, Action<HouseholdInvite> tweak)
    {
        var invite = new HouseholdInvite
        {
            HouseholdId = subject.HouseholdId,
            InvitedByPersonId = subject.PersonId,
            InvitedPersonId = subject.HouseholdMemberPersonId,
            TokenHash = ServiceTokenSecret.Hash(ServiceTokenSecret.Generate()),
            ExpiresAt = DateTime.UtcNow.Add(HouseholdFieldRules.InviteTtl),
        };
        tweak(invite);

        return database.AddAsServiceRole(db => db.HouseholdInvites.Add(invite), Cancellation);
    }

    private static string SqlStateOf(DbUpdateException refusal) =>
        Assert.IsType<PostgresException>(refusal.InnerException).SqlState;
}
