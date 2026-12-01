using FinoboPlatform.Core.Modules.Onboarding.Recall;

namespace FinoboPlatform.Core.Modules.Onboarding.Interfaces;

/// <summary>
/// Reads back what a person's own onboarding stored: their newest run's figures and their goals.
/// The one call in this module that runs in the <em>caller's</em> scope, so <c>select own</c> makes the answer safe.
/// </summary>
public interface IOnboardingRecallRepository
{
    /// <summary>What <c>GET /onboarding/result</c> serves the caller.</summary>
    /// <returns><see langword="null"/> where they have no <c>platform.person</c> row at all.</returns>
    Task<OnboardingRecall?> FindRecallAsync(Guid authUserId, CancellationToken cancellationToken);
}
