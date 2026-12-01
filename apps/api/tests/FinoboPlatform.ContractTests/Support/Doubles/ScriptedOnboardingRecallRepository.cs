using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Recall;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the recall read, scripted to reach all four branches of <c>GET /onboarding/result</c>.</summary>
internal sealed class ScriptedOnboardingRecallRepository : IOnboardingRecallRepository
{
    /// <summary>What the read answers with. Null is "no person row".</summary>
    internal OnboardingRecall? Recall { get; set; } = OnboardingApiHost.RecalledRun;

    /// <summary>Thrown instead of answering, for the failure path.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Which caller the last read was made for.</summary>
    internal Guid? LastAuthUserId { get; private set; }

    public Task<OnboardingRecall?> FindRecallAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        LastAuthUserId = authUserId;

        return Failure is null ? Task.FromResult(Recall) : Task.FromException<OnboardingRecall?>(Failure);
    }
}
