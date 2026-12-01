using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>One adult member's recorded income, read as the caller under RLS.</summary>
internal sealed class HouseholdIncomeHistory(PlatformScopeFactory scopes, IPersonDirectory people, ILogger logger)
{
    /// <summary>One adult member's recorded income, oldest first.</summary>
    /// <exception cref="NotFoundException">The caller has no household, that member is not an adult in it, or has no income.</exception>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    internal Task<EconomySnapshot> FindIncomeHistoryAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken) =>
        scopes.RunAsUserAsync(
            authUserId,
            database => ReadIncomeHistoryAsync(database, authUserId, personId, cancellationToken),
            logger.LogReadFailed,
            HouseholdMessages.ReadFailed,
            cancellationToken);

    /// <summary>Resolves the caller, then reads that member's income history.</summary>
    private async Task<EconomySnapshot> ReadIncomeHistoryAsync(
        PlatformDbContext database,
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var callerPersonId = await people.FindPersonIdAsync(authUserId, cancellationToken);

        if (callerPersonId is null)
        {
            throw new NotFoundException(AuthMessages.PersonNotFound);
        }

        return await IncomeHistoryOfAsync(database, callerPersonId.Value, personId, cancellationToken);
    }

    /// <summary>The adult member's income rows, oldest first.</summary>
    private static async Task<EconomySnapshot> IncomeHistoryOfAsync(
        PlatformDbContext database,
        Guid callerPersonId,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var householdId = await database.People
            .AsNoTracking()
            .Where(person => person.Id == callerPersonId)
            .Select(person => person.HouseholdId)
            .FirstOrDefaultAsync(cancellationToken);

        if (householdId is not { } id)
        {
            throw new NotFoundException(AuthMessages.PersonNotFound);
        }

        var isAdultMember = await database.People.AsNoTracking().AnyAsync(
            member => member.Id == personId && member.HouseholdId == id && !member.IsChild,
            cancellationToken);

        if (!isAdultMember)
        {
            throw new NotFoundException(HouseholdMessages.MemberNotFound);
        }

        var incomeHistory = await database.Economies
            .AsNoTracking()
            .Where(economy => economy.PersonId == personId)
            .OrderBy(economy => economy.CreatedAt)
            .ThenBy(economy => economy.Id)
            .Select(economy => new { economy.GrossIncomeMonthly, economy.NetIncomeMonthly })
            .ToListAsync(cancellationToken);

        return EconomySnapshot.Of(
            incomeHistory.Select(income => income.GrossIncomeMonthly).ToList(),
            incomeHistory.Select(income => income.NetIncomeMonthly).ToList())
            ?? throw new NotFoundException(HouseholdMessages.MemberNotFound);
    }
}
