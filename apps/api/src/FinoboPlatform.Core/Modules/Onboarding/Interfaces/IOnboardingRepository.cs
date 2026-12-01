using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Core.Modules.Onboarding.Interfaces;

/// <summary>
/// The calculation step's case writes and the purge of unclaimed cases. Each write is one
/// <c>SECURITY DEFINER</c> call in its own <c>service_role</c> scope, and a refusal raises
/// <see cref="Errors.InternalErrorException"/> with <see cref="OnboardingMessages.CaseWriteFailed"/>.
/// </summary>
public interface IOnboardingRepository
{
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

}
