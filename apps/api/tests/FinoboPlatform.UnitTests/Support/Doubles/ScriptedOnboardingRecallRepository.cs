using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Recall;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Answers the recall read with whatever a test put in front of it.</summary>
internal sealed class ScriptedOnboardingRecallRepository : IOnboardingRecallRepository
{
    /// <summary>What the read answers, or null for a caller with no person row.</summary>
    internal OnboardingRecall? Recalled { get; set; }

    /// <inheritdoc/>
    public Task<OnboardingRecall?> FindRecallAsync(Guid authUserId, CancellationToken cancellationToken) =>
        Task.FromResult(Recalled);
}
