using Microsoft.EntityFrameworkCore;
using Person = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The row locks the household writes take before they read what they change.</summary>
internal static class HouseholdLocks
{
    /// <summary>Locks the household row for this transaction.</summary>
    internal static Task<int> LockHouseholdAsync(
        PlatformDbContext database,
        Guid householdId,
        CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM platform.household WHERE id = {householdId} FOR UPDATE",
            cancellationToken);

    /// <summary>Locks the person row for this transaction.</summary>
    internal static Task<int> LockPersonAsync(PlatformDbContext database, Guid personId, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM platform.person WHERE id = {personId} FOR UPDATE",
            cancellationToken);

    /// <summary>Locks the invite row for this transaction.</summary>
    internal static Task<int> LockInviteAsync(PlatformDbContext database, Guid inviteId, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM platform.household_invite WHERE id = {inviteId} FOR UPDATE",
            cancellationToken);

    /// <summary>Locks the person row, then reads it tracked.</summary>
    internal static async Task<Person> LockAndReadPersonAsync(
        PlatformDbContext database,
        Guid personId,
        CancellationToken cancellationToken)
    {
        await LockPersonAsync(database, personId, cancellationToken);

        return await database.People.SingleAsync(person => person.Id == personId, cancellationToken);
    }
}
