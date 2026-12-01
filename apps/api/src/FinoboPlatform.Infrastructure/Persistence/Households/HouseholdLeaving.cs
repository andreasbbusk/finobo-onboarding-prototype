using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The caller leaving their household, which another adult with a login keeps.</summary>
internal sealed class HouseholdLeaving(PlatformScopeFactory scopes, ILogger logger)
{
    /// <summary>Unlinks the caller from their household.</summary>
    internal async Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        try
        {
            await scopes.RunAsBackendAsync(
                database => LeaveCoreAsync(database, authUserId, cancellationToken),
                cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw DbFailure.Failed(
                failure,
                (sqlState, message, hint) => logger.LogLeaveFailed(authUserId, sqlState, message, hint),
                HouseholdMessages.LeaveFailed);
        }
    }

    /// <summary>Re-reads the caller after the lock, so a move that committed first is not cleared.</summary>
    private static async Task LeaveCoreAsync(
        PlatformDbContext database,
        Guid authUserId,
        CancellationToken cancellationToken)
    {
        if (await HouseholdMemberRules.HouseholdIdOfAsync(database, authUserId, cancellationToken) is not { } householdId)
        {
            throw new NotFoundException(AuthMessages.PersonNotFound);
        }

        await HouseholdLocks.LockHouseholdAsync(database, householdId, cancellationToken);

        var caller = await database.People.SingleOrDefaultAsync(
            person => person.AuthUserId == authUserId && person.HouseholdId == householdId,
            cancellationToken);

        if (caller is null)
        {
            throw new NotFoundException(AuthMessages.PersonNotFound);
        }

        var membersWithAccount = await database.People.CountAsync(
            person => person.HouseholdId == householdId && !person.IsChild && person.AuthUserId != null,
            cancellationToken);

        if (membersWithAccount <= 1)
        {
            throw new BadRequestException(HouseholdMessages.LastAdultWithLoginCannotLeave);
        }

        caller.HouseholdId = null;
        HouseholdMemberRules.MarkFullTimeAdult(caller);

        await database.SaveChangesAsync(cancellationToken);
    }
}
