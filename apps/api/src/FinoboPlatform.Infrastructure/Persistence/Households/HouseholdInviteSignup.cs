using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The invited person a signup starts from, and whether confirm may still link them.</summary>
internal sealed class HouseholdInviteSignup(PlatformScopeFactory scopes, ILogger logger, TimeProvider clock)
{
    /// <summary>The invited person of a live invite, while they have no login.</summary>
    /// <returns><see langword="null"/> when the token is not a live invite, or the person has a login.</returns>
    internal Task<Guid?> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken)
    {
        HouseholdInviteToken.RejectBlank(rawToken);

        return scopes.RunAsBackendAsync(
            database => ReadSignupInvitedPersonAsync(database, rawToken, clock.GetUtcNow().UtcDateTime, cancellationToken),
            logger.LogInviteLandingFailed,
            HouseholdMessages.ResolveInviteFailed,
            cancellationToken);
    }

    /// <summary>
    /// True when no invite names <paramref name="personId"/>, or one of them is still live.
    /// </summary>
    internal Task<bool> MayLinkSignupAsync(Guid personId, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => ReadMayLinkSignupAsync(
                database,
                personId,
                clock.GetUtcNow().UtcDateTime,
                cancellationToken),
            logger.LogInviteeLookupFailed,
            HouseholdMessages.ResolveInviteFailed,
            cancellationToken);

    private static Task<Guid?> ReadSignupInvitedPersonAsync(
        PlatformDbContext database,
        string rawToken,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var tokenHash = ServiceTokenSecret.Hash(rawToken);

        return database.HouseholdInvites
            .AsNoTracking()
            .Where(row => row.TokenHash == tokenHash && row.InvitedPerson.AuthUserId == null)
            .Where(HouseholdLiveInvite.IsLive(now))
            .Select(row => (Guid?)row.InvitedPersonId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>A person with no invite row is a plain signup. One live row is enough.</summary>
    private static async Task<bool> ReadMayLinkSignupAsync(
        PlatformDbContext database,
        Guid personId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var namingThisPerson = database.HouseholdInvites
            .AsNoTracking()
            .Where(invite => invite.InvitedPersonId == personId);

        if (!await namingThisPerson.AnyAsync(cancellationToken))
        {
            return true;
        }

        return await namingThisPerson.Where(HouseholdLiveInvite.IsLive(now)).AnyAsync(cancellationToken);
    }
}
