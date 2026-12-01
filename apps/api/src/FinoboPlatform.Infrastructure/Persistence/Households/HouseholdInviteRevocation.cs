using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>Revoking the caller's live invite — on its own, or when a mailed resend replaces it.</summary>
internal sealed class HouseholdInviteRevocation(PlatformScopeFactory scopes, ILogger logger, TimeProvider clock)
{
    /// <summary>Revokes the caller's live invite, if any.</summary>
    /// <returns>The household id.</returns>
    internal Task<Guid?> RevokeInviteAsync(Guid authUserId, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => RevokeInviteCoreAsync(database, authUserId, cancellationToken),
            (errorCode, dbMessage, hint) => logger.LogRevokeInviteFailed(authUserId, errorCode, dbMessage, hint),
            HouseholdMessages.RevokeInviteFailed,
            cancellationToken);

    /// <summary>Revokes the mailed invite. An unmailed row stays.</summary>
    /// <returns>How many rows were revoked: 0 or 1.</returns>
    internal static Task<int> RevokeLiveInviteAsync(
        PlatformDbContext database,
        Guid householdId,
        DateTime revokedAt,
        CancellationToken cancellationToken) =>
        database.HouseholdInvites
            .Where(invite =>
                invite.HouseholdId == householdId
                && invite.MailedAt != null
                && invite.AcceptedAt == null
                && invite.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(invite => invite.RevokedAt, revokedAt), cancellationToken);

    /// <summary>Locks the caller's household and revokes its live invite.</summary>
    private async Task<Guid?> RevokeInviteCoreAsync(
        PlatformDbContext database,
        Guid authUserId,
        CancellationToken cancellationToken)
    {
        if (await HouseholdMemberRules.HouseholdIdOfAsync(database, authUserId, cancellationToken) is not { } householdId)
        {
            throw new NotFoundException(AuthMessages.PersonNotFound);
        }

        await HouseholdLocks.LockHouseholdAsync(database, householdId, cancellationToken);

        await RevokeLiveInviteAsync(database, householdId, clock.GetUtcNow().UtcDateTime, cancellationToken);

        return householdId;
    }
}
