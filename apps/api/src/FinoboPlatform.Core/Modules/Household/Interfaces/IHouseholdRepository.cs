namespace FinoboPlatform.Core.Modules.Household.Interfaces;

/// <summary>The household write, behind a port <c>Core</c> owns. It runs in a <c>service_role</c> scope of its own.</summary>
public interface IHouseholdRepository
{
    /// <summary>
    /// Provisions the caller's household, or returns the one they already have.
    /// </summary>
    /// <param name="economy">Written onto a new household only.</param>
    /// <returns>The household id.</returns>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task<Guid> CreateAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken);
}
