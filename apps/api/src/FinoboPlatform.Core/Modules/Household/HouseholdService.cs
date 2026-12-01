using FinoboPlatform.Core.Modules.Household.Interfaces;

namespace FinoboPlatform.Core.Modules.Household;

/// <summary>The household module's application service: provisioning the calculation step's household.</summary>
public sealed class HouseholdService(IHouseholdRepository repository) : IHouseholdService
{
    /// <inheritdoc/>
    public Task<Guid> CreateHouseholdAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken) =>
        repository.CreateAsync(personId, adults, children, economy, cancellationToken);
}
