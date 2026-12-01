using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Core.Modules.Onboarding.Interfaces;

/// <summary>
/// The four onboarding writes in funnel order, plus the stamp that closes their window. Each is one
/// <c>SECURITY DEFINER</c> call in its own <c>service_role</c> scope, and a refusal raises
/// <see cref="Errors.InternalErrorException"/>: with <see cref="OnboardingMessages.CaseWriteFailed"/> from the
/// property, goal and loan writes, which the calculation step and create-account share, and with
/// <see cref="OnboardingMessages.CreateAccountFailed"/> from the contact write.
/// </summary>
public interface IOnboardingRepository
{
    /// <summary>The person on this address, matched like <c>person_email_unique_idx</c>. Privileged.</summary>
    /// <returns><see langword="null"/> where there is none.</returns>
    Task<ExistingPerson?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>The person row with this id. Privileged.</summary>
    /// <returns><see langword="null"/> where there is none.</returns>
    Task<ExistingPerson?> FindAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>Deletes an abandoned signup from this number. Re-checks the row under its lock.</summary>
    /// <param name="verifiedPhone">The proved number.</param>
    /// <exception cref="Errors.ConflictException">The row has a login.</exception>
    /// <exception cref="Errors.BadRequestException">The row is not an abandoned signup from this number.</exception>
    /// <exception cref="Errors.InternalErrorException">The delete was refused.</exception>
    Task DeleteAbandonedAsync(Guid personId, string verifiedPhone, CancellationToken cancellationToken);

    /// <summary>
    /// Hard-deletes every unclaimed case whose claim expired before <paramref name="claimExpiredBefore"/>, with its
    /// loans, the properties only it holds, and its household and placeholder members (D192). Privileged.
    /// </summary>
    /// <returns>How many cases were deleted.</returns>
    Task<int> DeleteUnclaimedCasesAsync(DateTimeOffset claimExpiredBefore, CancellationToken cancellationToken);

    /// <summary><c>start_onboarding_session</c> — the property, its person link and any valuation.</summary>
    /// <returns>The property id.</returns>
    Task<Guid> StartSessionAsync(Guid personId, EnrichedProperty enriched, CancellationToken cancellationToken);

    /// <summary>
    /// <c>save_onboarding_goals</c> — replaces the person's goal set. Never pass an empty set:
    /// the function raises <c>22023</c>, so a replace can never wipe a goal set to zero.
    /// </summary>
    Task SaveGoalsAsync(
        Guid personId,
        IReadOnlyList<OnboardingGoal> goals,
        CancellationToken cancellationToken);

    /// <summary><c>save_onboarding_loans</c> — replaces the loan set, its links and its mortgage detail.</summary>
    Task SaveLoansAsync(
        Guid personId,
        Guid propertyId,
        IReadOnlyList<OnboardingLoan> loans,
        CancellationToken cancellationToken);

    /// <summary><c>save_contact_with_consents</c> — the contact PII and its consents, in one transaction.</summary>
    /// <param name="source">Consent provenance, stamped onto every event.</param>
    /// <returns><see langword="false"/> where the function raised <c>P0002</c>, which the caller answers 404.</returns>
    Task<bool> SaveContactAsync(
        Guid personId,
        OnboardingContact contact,
        string source,
        CancellationToken cancellationToken);

    /// <summary>Stamps the confirmed phone and completed onboarding, closing the four writes' window.</summary>
    /// <returns><see langword="false"/> where the person row has gone, which the caller answers 404.</returns>
    Task<bool> CompleteRegistrationAsync(Guid personId, CancellationToken cancellationToken);
}
