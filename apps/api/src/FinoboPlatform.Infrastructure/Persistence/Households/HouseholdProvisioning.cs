using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Economy = FinoboPlatform.Infrastructure.Persistence.Entities.Economy;
using HouseholdEntity = FinoboPlatform.Infrastructure.Persistence.Entities.Household;
using Person = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The household signup provisions, with a placeholder for each member it was told about.</summary>
internal sealed class HouseholdProvisioning(PlatformScopeFactory scopes, ILogger logger)
{
    /// <summary>Provisions the person's household, or returns the one they already have.</summary>
    /// <returns>The household id.</returns>
    /// <exception cref="InternalErrorException">The write was refused.</exception>
    internal Task<Guid> CreateAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => ProvisionAsync(database, personId, adults, children, economy, cancellationToken),
            (errorCode, dbMessage, hint) => logger.LogProvisionFailed(errorCode, dbMessage, hint),
            HouseholdMessages.CreateFailed,
            cancellationToken);

    /// <summary>
    /// Locks the person row first so two concurrent signups cannot both insert a household.
    /// Counts are clamped rather than refused, so an out-of-range value never fails signup.
    /// </summary>
    private static async Task<Guid> ProvisionAsync(
        PlatformDbContext database,
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken)
    {
        await HouseholdLocks.LockPersonAsync(database, personId, cancellationToken);

        var caller = await database.People
            .SingleOrDefaultAsync(person => person.Id == personId, cancellationToken)
            ?? throw new InternalErrorException(HouseholdMessages.CreateFailed);

        if (caller.HouseholdId is { } existing)
        {
            return existing;
        }

        var household = new HouseholdEntity { Id = Guid.NewGuid(), FixedMonthlyExpenses = economy.FixedMonthlyExpenses };
        database.Households.Add(household);
        LinkCaller(caller, household, economy);
        AddPlaceholderMembers(database, household, adults, children, economy);

        await database.SaveChangesAsync(cancellationToken);

        return household.Id;
    }

    /// <summary>Attaches the caller to the new household as a full-time adult, with its bank and salary when given.</summary>
    private static void LinkCaller(Person caller, HouseholdEntity household, HouseholdEconomy economy)
    {
        caller.Household = household;
        // Callers without a bank provision too, and must not erase a bank the person already has.
        caller.CurrentBank = economy.CurrentBank ?? caller.CurrentBank;
        AddIncome(caller, economy.FirstAdultSalary);
        HouseholdMemberRules.MarkFullTimeAdult(caller);
    }

    /// <summary>Inserts the extra adults, with the bank and the second adult's salary, and children, clamped to the caps.</summary>
    private static void AddPlaceholderMembers(
        PlatformDbContext database,
        HouseholdEntity household,
        int adults,
        int children,
        HouseholdEconomy economy)
    {
        // Signup never asks for zero adults — the caller linked above is always the first.
        var extraAdults = Math.Clamp(adults, 1, HouseholdFieldRules.MaxHouseholdAdults) - 1;
        var childCount = Math.Clamp(children, 0, HouseholdFieldRules.MaxChildren);

        for (var i = 0; i < extraAdults; i++)
        {
            var adult = Placeholder(household, isChild: false, economy.CurrentBank);
            AddIncome(adult, i == 0 ? economy.SecondAdultSalary : null);
            database.People.Add(adult);
        }

        for (var i = 0; i < childCount; i++)
        {
            database.People.Add(Placeholder(household, isChild: true, currentBank: null));
        }
    }

    /// <summary>A member with no name, linked to the household.</summary>
    private static Person Placeholder(HouseholdEntity household, bool isChild, string? currentBank) =>
        new()
        {
            Id = Guid.NewGuid(),
            Household = household,
            IsChild = isChild,
            IsPartTime = false,
            CurrentBank = currentBank,
        };

    // An adult with no salary stated keeps no income row, as a member linked without one does.
    private static void AddIncome(Person adult, MonthlySalary? salary)
    {
        if (salary is { } stated)
        {
            adult.Economies.Add(new Economy { GrossIncomeMonthly = stated.Gross, NetIncomeMonthly = stated.Net });
        }
    }
}
