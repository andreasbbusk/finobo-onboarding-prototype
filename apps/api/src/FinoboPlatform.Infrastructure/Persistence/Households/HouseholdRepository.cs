using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>The household port. See <c>docs/api/modules/household.md</c>.</summary>
internal sealed class HouseholdRepository(
    PlatformScopeFactory scopes,
    ILogger<HouseholdRepository> logger) : IHouseholdRepository
{
    private readonly HouseholdProvisioning _provisioning = new HouseholdProvisioning(scopes, logger);

    /// <inheritdoc/>
    public Task<Guid> CreateAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken) =>
        _provisioning.CreateAsync(personId, adults, children, economy, cancellationToken);
}
