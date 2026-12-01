using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Onboarding;

/// <summary>The deletes that remove an abandoned signup or an expired unclaimed case, and the rows only it owns.</summary>
internal static class UnregisteredPersonDeletes
{
    /// <summary>Deletes the person with the properties, loans, household and placeholder members it alone holds.</summary>
    /// <exception cref="ConflictException">The person gained a login or finished onboarding meanwhile.</exception>
    internal static async Task DeleteAsync(PlatformDbContext database, Guid personId, CancellationToken cancellationToken)
    {
        var abandonedPersonIds = Unregistered(database).Where(person => person.Id == personId).Select(person => person.Id);

        await DeleteSolePropertiesAsync(database, abandonedPersonIds, cancellationToken);
        await DeleteLoansAsync(database, abandonedPersonIds, cancellationToken);
        await DeleteAbandonedHouseholdsAsync(database, abandonedPersonIds, cancellationToken);

        if (await DeletePeopleAsync(database, abandonedPersonIds, cancellationToken) == 0)
        {
            throw new ConflictException(AuthModuleMessages.AccountAlreadyExists);
        }
    }

    /// <summary>
    /// Deletes every unclaimed case whose claim expired before the cutoff, with its loans, the properties only it
    /// holds, and its household and placeholder members.
    /// </summary>
    /// <returns>How many cases were deleted.</returns>
    internal static async Task<int> DeleteUnclaimedCasesAsync(
        PlatformDbContext database,
        DateTime claimExpiredBefore,
        CancellationToken cancellationToken)
    {
        var expiredPersonIds = Unregistered(database)
            .Where(person => person.ClaimExpiresAt < claimExpiredBefore)
            .Select(person => person.Id);

        await DeleteSolePropertiesAsync(database, expiredPersonIds, cancellationToken);
        await DeleteLoansAsync(database, expiredPersonIds, cancellationToken);
        await DeleteAbandonedHouseholdsAsync(database, expiredPersonIds, cancellationToken);

        return await DeletePeopleAsync(database, expiredPersonIds, cancellationToken);
    }

    private static IQueryable<Person> Unregistered(PlatformDbContext database) =>
        database.People.Where(person => person.AuthUserId == null && person.OnboardingCompletedAt == null);

    private static Task<int> DeleteSolePropertiesAsync(
        PlatformDbContext database,
        IQueryable<Guid> personIds,
        CancellationToken cancellationToken) =>
        database.Properties
            .Where(property => property.People.Any(owner => personIds.Contains(owner.Id))
                && property.People.All(owner => personIds.Contains(owner.Id)))
            .ExecuteDeleteAsync(cancellationToken);

    private static Task<int> DeleteLoansAsync(
        PlatformDbContext database,
        IQueryable<Guid> personIds,
        CancellationToken cancellationToken) =>
        database.Loans
            .Where(loan => loan.People.Any(owner => personIds.Contains(owner.Id)))
            .ExecuteDeleteAsync(cancellationToken);

    /// <summary>Deletes the households of these people that no other member has a login to, with their placeholder members.</summary>
    private static async Task DeleteAbandonedHouseholdsAsync(
        PlatformDbContext database,
        IQueryable<Guid> personIds,
        CancellationToken cancellationToken)
    {
        var abandonedHouseholds = database.Households
            .Where(household => household.People.Any(member => personIds.Contains(member.Id))
                && household.People.All(member => personIds.Contains(member.Id) || member.AuthUserId == null));

        // Placeholders first: the household's on-delete set null would leave a child with no
        // household, which person_household_link_chk refuses.
        await database.People
            .Where(member => !personIds.Contains(member.Id)
                && member.AuthUserId == null
                && abandonedHouseholds.Any(household => household.Id == member.HouseholdId))
            .ExecuteDeleteAsync(cancellationToken);

        await abandonedHouseholds.ExecuteDeleteAsync(cancellationToken);
    }

    private static Task<int> DeletePeopleAsync(
        PlatformDbContext database,
        IQueryable<Guid> personIds,
        CancellationToken cancellationToken) =>
        database.People
            .Where(person => personIds.Contains(person.Id))
            .ExecuteDeleteAsync(cancellationToken);
}
