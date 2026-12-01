using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Stands in for household provisioning, so the calculation step can be exercised without Postgres. It records what
/// the last call asked for and answers a fresh household id.
/// </summary>
internal sealed class ScriptedHouseholdRepository : IHouseholdRepository
{
    /// <summary>The adult and child counts the last provisioning call asked for; null before any.</summary>
    internal (int Adults, int Children)? RequestedSize { get; private set; }

    /// <summary>The bank, expenses and salaries the last provisioning call was given; null before any.</summary>
    internal HouseholdEconomy? RequestedEconomy { get; private set; }

    /// <inheritdoc/>
    public Task<Guid> CreateAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken)
    {
        RequestedSize = (adults, children);
        RequestedEconomy = economy;

        return Task.FromResult(Guid.NewGuid());
    }
}
