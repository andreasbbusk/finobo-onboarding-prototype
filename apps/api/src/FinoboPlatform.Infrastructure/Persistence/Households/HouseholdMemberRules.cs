using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using Microsoft.EntityFrameworkCore;
using Person = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The reads and rules more than one household write shares.</summary>
internal static class HouseholdMemberRules
{
    /// <summary>The caller's household id, or <see langword="null"/> where they have none.</summary>
    internal static Task<Guid?> HouseholdIdOfAsync(
        PlatformDbContext database,
        Guid authUserId,
        CancellationToken cancellationToken) =>
        database.People
            .Where(person => person.AuthUserId == authUserId)
            .Select(person => person.HouseholdId)
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Refuses the write when the household is already at the cap for that kind of member.</summary>
    /// <exception cref="ConflictException">The household is already at the cap for that kind of member.</exception>
    internal static async Task GuardCapAsync(
        PlatformDbContext database,
        Guid householdId,
        bool isChild,
        CancellationToken cancellationToken)
    {
        var cap = isChild ? HouseholdFieldRules.MaxChildren : HouseholdFieldRules.MaxHouseholdAdults;
        var current = await database.People.CountAsync(
            member => member.HouseholdId == householdId && member.IsChild == isChild,
            cancellationToken);

        if (current >= cap)
        {
            throw new ConflictException(
                isChild ? HouseholdMessages.ChildCapReached : HouseholdMessages.AdultCapReached);
        }
    }

    /// <summary>Marks the person an adult on full time.</summary>
    internal static void MarkFullTimeAdult(Person person)
    {
        person.IsChild = false;
        person.IsPartTime = false;
    }

    /// <summary>Whether the failure is a unique constraint refusing the write.</summary>
    internal static bool IsUniqueViolation(Exception failure) =>
        SqlState.Is(failure, SqlState.UniqueViolation);
}
