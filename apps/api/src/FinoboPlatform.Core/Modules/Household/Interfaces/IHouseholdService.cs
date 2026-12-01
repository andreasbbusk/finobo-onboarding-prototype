namespace FinoboPlatform.Core.Modules.Household.Interfaces;

/// <summary>The household module's application service: provisioning the calculation step's household.</summary>
public interface IHouseholdService
{
    /// <summary>
    /// Provisions the caller's household, or returns the one they already have.
    /// Idempotent, so this is safe to call more than once for the same person.
    /// </summary>
    /// <param name="economy">Written onto a new household only.</param>
    /// <returns>The household id.</returns>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task<Guid> CreateHouseholdAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken);
}
