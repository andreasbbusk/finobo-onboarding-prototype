using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HouseholdInviteEntity = FinoboPlatform.Infrastructure.Persistence.Entities.HouseholdInvite;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>What the invite link lands on: whether the token is live, and whether the invitee has a login.</summary>
internal sealed class HouseholdInviteLanding(PlatformScopeFactory scopes, ILogger logger, TimeProvider clock)
{
    /// <summary>The live invite for <paramref name="rawToken"/>, if any.</summary>
    /// <returns><see langword="null"/> where there is no live invite for that token.</returns>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    internal Task<InviteLanding?> FindLiveInviteLandingAsync(string rawToken, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => ReadLiveInviteLandingAsync(database, rawToken, clock.GetUtcNow().UtcDateTime, cancellationToken),
            logger.LogInviteLandingFailed,
            HouseholdMessages.ResolveInviteFailed,
            cancellationToken);

    /// <summary>The landing's query, projecting the invited person a signup starts from.</summary>
    internal Task<Invitee?> FindLiveInviteeAsync(string rawToken, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => ReadLiveInviteeAsync(database, rawToken, clock.GetUtcNow().UtcDateTime, cancellationToken),
            logger.LogInviteeLookupFailed,
            HouseholdMessages.ResolveInviteFailed,
            cancellationToken);

    /// <summary>
    /// Hash, then the live row. Expired, revoked, accepted and unmailed all look the same: no row.
    /// </summary>
    private static async Task<InviteLanding?> ReadLiveInviteLandingAsync(
        PlatformDbContext database,
        string rawToken,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var invited = await LiveInvites(database, ServiceTokenSecret.Hash(rawToken), now)
            .Select(row => new { row.InvitedPerson.AuthUserId })
            .SingleOrDefaultAsync(cancellationToken);

        if (invited is null)
        {
            return null;
        }

        return new InviteLanding(invited.AuthUserId is not null);
    }

    private static Task<Invitee?> ReadLiveInviteeAsync(
        PlatformDbContext database,
        string rawToken,
        DateTime now,
        CancellationToken cancellationToken) =>
        LiveInvites(database, ServiceTokenSecret.Hash(rawToken), now)
            .Select(row => new Invitee(
                row.InvitedPerson.Id,
                row.InvitedPerson.Email,
                row.InvitedPerson.FirstName,
                row.InvitedPerson.AuthUserId != null))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>The invite for the hash, unless it is expired, revoked, accepted or not mailed yet.</summary>
    private static IQueryable<HouseholdInviteEntity> LiveInvites(
        PlatformDbContext database,
        string tokenHash,
        DateTime now) =>
        database.HouseholdInvites
            .AsNoTracking()
            .Where(row => row.TokenHash == tokenHash)
            .Where(HouseholdLiveInvite.IsLive(now));
}
