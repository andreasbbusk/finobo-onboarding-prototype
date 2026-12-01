using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Core.Modules.Calculators.Interfaces;

/// <summary>Runs the refinancing calculator for a person and stores the result.</summary>
public interface ICalculatorRunner
{
    /// <summary>Calculates the case a signed-in caller sent and stores the run under the refinancing key.</summary>
    /// <param name="authUserId">The account id the session carries.</param>
    /// <exception cref="Errors.NotFoundException">The caller has no person row.</exception>
    /// <exception cref="Errors.InternalErrorException">The person lookup was refused.</exception>
    /// <exception cref="InvalidOperationException">The case cannot be calculated, which its validation should rule out.</exception>
    Task<RefinancingCalculatorRun> RunForCallerAsync(
        Guid authUserId,
        RefinancingRequest request,
        CancellationToken cancellationToken);

    /// <summary>Calculates over a property and loans the caller supplies, and stores the run under the onboarding key.</summary>
    /// <param name="loans">The person's loans, each with the id its row was written under.</param>
    /// <returns><see langword="null"/> where the case cannot be calculated, so nothing is stored.</returns>
    Task<RefinancingCalculatorRun?> RunForPersonAsync(
        Guid personId,
        CalculatorProperty calculatorProperty,
        IReadOnlyList<OnboardingLoan> loans,
        CancellationToken cancellationToken);

    /// <summary>Stores a calculation already made over <paramref name="loans"/> under the onboarding key, without calculating again.</summary>
    /// <param name="loans">The loans calculated, in order, each with the id its row was written under.</param>
    Task<RefinancingCalculatorRun> StoreForPersonAsync(
        Guid personId,
        IReadOnlyList<OnboardingLoan> loans,
        RefinancingOutcome.Calculated calculation,
        CancellationToken cancellationToken);
}
