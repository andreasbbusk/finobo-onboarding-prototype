using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Economy = FinoboPlatform.Infrastructure.Persistence.Entities.Economy;
using Person = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>A partial update to one household member, income included.</summary>
internal sealed class HouseholdMemberPatching(PlatformScopeFactory scopes, ILogger logger)
{
    /// <summary>Applies a partial update to a household member.</summary>
    /// <returns>The person's id.</returns>
    internal async Task<Guid> PatchPersonAsync(
        Guid authUserId,
        Guid personId,
        HouseholdPersonPatch person,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);

        try
        {
            return await scopes.RunAsBackendAsync(
                database => PatchHouseholdPersonAsync(database, authUserId, personId, person, cancellationToken),
                cancellationToken);
        }
        // A lone figure can break net-within-gross against the stored row, which the DTO cannot see. Other check failures stay a 500.
        catch (Exception failure) when (IsNetAboveGross(failure))
        {
            throw new BadRequestException(HouseholdMessages.EconomyNetExceedsGross);
        }
        catch (Exception failure) when (HouseholdMemberRules.IsUniqueViolation(failure))
        {
            throw new BadRequestException(HouseholdMessages.EmailAlreadyInUse);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw DbFailure.Failed(
                failure,
                (sqlState, message, hint) => logger.LogPatchFailed(personId, sqlState, message, hint),
                HouseholdMessages.PatchFailed);
        }
    }

    /// <summary>Writes the patch onto the household member.</summary>
    private static async Task<Guid> PatchHouseholdPersonAsync(
        PlatformDbContext database,
        Guid authUserId,
        Guid personId,
        HouseholdPersonPatch person,
        CancellationToken cancellationToken)
    {
        if (await HouseholdMemberRules.HouseholdIdOfAsync(database, authUserId, cancellationToken) is not { } householdId)
        {
            throw new NotFoundException(AuthMessages.PersonNotFound);
        }

        await HouseholdLocks.LockHouseholdAsync(database, householdId, cancellationToken);

        var member = await database.People.SingleOrDefaultAsync(
            storedPerson => storedPerson.Id == personId && storedPerson.HouseholdId == householdId,
            cancellationToken);

        if (member is null)
        {
            throw new NotFoundException(HouseholdMessages.MemberNotFound);
        }

        person.GuardAgainst(member.IsChild, member.AuthUserId is not null);
        ApplyPatch(person, member);

        if (person.Economy is { } economy)
        {
            await AppendEconomyIfChangedAsync(database, member.Id, economy, cancellationToken);
        }

        await database.SaveChangesAsync(cancellationToken);

        return member.Id;
    }

    /// <summary>Copies each present field onto the member.</summary>
    private static void ApplyPatch(HouseholdPersonPatch person, Person member)
    {
        person.FirstName.ApplyTo(value => member.FirstName = value);
        person.LastName.ApplyTo(value => member.LastName = value);
        person.DateOfBirth.ApplyTo(value => member.DateOfBirth = value);
        person.JobTitle.ApplyTo(value => member.JobTitle = value);
        person.HiredOn.ApplyTo(value => member.HiredOn = value);
        person.Email.ApplyTo(value => member.Email = value);
        person.Phone.ApplyTo(value => member.Phone = value);
        person.IsPartTime.ApplyTo(value => member.IsPartTime = value);
    }

    /// <summary>
    /// Inserts a new row only where the resolved gross/net pair differs from the member's
    /// current one — economy is append-only, so a same-value patch is a no-op rather than a
    /// duplicate row. A figure the patch does not carry keeps the current one, which is what
    /// lets a lone out-of-range figure still trip <c>economy_net_within_gross</c>.
    /// </summary>
    private static async Task AppendEconomyIfChangedAsync(
        PlatformDbContext database,
        Guid personId,
        EconomyPatch economy,
        CancellationToken cancellationToken)
    {
        var current = await database.Economies
            .Where(storedEconomy => storedEconomy.PersonId == personId)
            .OrderByDescending(storedEconomy => storedEconomy.CreatedAt)
            .ThenByDescending(storedEconomy => storedEconomy.Id)
            .Select(storedEconomy => new { storedEconomy.GrossIncomeMonthly, storedEconomy.NetIncomeMonthly })
            .FirstOrDefaultAsync(cancellationToken);

        var (gross, net) = economy.Resolve(current?.GrossIncomeMonthly ?? 0, current?.NetIncomeMonthly ?? 0);

        if (current is not null && current.GrossIncomeMonthly == gross && current.NetIncomeMonthly == net)
        {
            return;
        }

        database.Economies.Add(new Economy { PersonId = personId, GrossIncomeMonthly = gross, NetIncomeMonthly = net });
    }

    private const string NetWithinGrossConstraint = "economy_net_within_gross";

    private static bool IsNetAboveGross(Exception failure) =>
        SqlState.Is(failure, SqlState.CheckViolation, NetWithinGrossConstraint);
}
