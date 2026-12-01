using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.UnitTests.Support.Examples;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// Stands in for the calculator module, keeping which run each caller asked for: the registration
/// discards the result, so only this tells a run that happened from a missing step.
/// </summary>
internal sealed class RecordingCalculatorRunner : ICalculatorRunner
{
    private readonly List<RequestedRun> _runs = [];

    /// <summary>Every run it was asked for, in order.</summary>
    internal IReadOnlyList<RequestedRun> Runs => _runs;

    /// <summary>Whether the run it reports could be stored.</summary>
    internal bool Persisted { get; set; } = true;

    /// <summary>Thrown instead of answering, for the fatal path.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Records the session and the case it was asked for, then answers or fails.</summary>
    public Task<RefinancingCalculatorRun> RunForCallerAsync(
        Guid authUserId,
        RefinancingRequest request,
        CancellationToken cancellationToken) =>
        Record(new RequestedRun(authUserId, PersonId: null, Loans: null, Property: null, request));

    /// <summary>Records the person, the property and the loans it was handed, then answers or fails.</summary>
    public async Task<RefinancingCalculatorRun?> RunForPersonAsync(
        Guid personId,
        CalculatorProperty calculatorProperty,
        IReadOnlyList<OnboardingLoan> loans,
        CancellationToken cancellationToken) =>
        await Record(new RequestedRun(AuthUserId: null, personId, loans, calculatorProperty, Request: null));

    /// <summary>Records the person, the loans and the calculation it was handed, then answers with that calculation's figures.</summary>
    public Task<RefinancingCalculatorRun> StoreForPersonAsync(
        Guid personId,
        IReadOnlyList<OnboardingLoan> loans,
        RefinancingOutcome.Calculated calculation,
        CancellationToken cancellationToken) =>
        Record(
            new RequestedRun(AuthUserId: null, personId, loans, Property: null, Request: null, calculation),
            new RefinancingCalculatorRun(RefinancingFigures.Of(calculation.Result), LoanCounts.Of(calculation.Result), Persisted));

    private Task<RefinancingCalculatorRun> Record(RequestedRun run, RefinancingCalculatorRun? answer = null)
    {
        _runs.Add(run);

        return Failure is null
            ? Task.FromResult(answer ?? new RefinancingCalculatorRun(SpecExampleFigures.One, SpecExample.OneLoanCounts, Persisted))
            : Task.FromException<RefinancingCalculatorRun>(Failure);
    }

    /// <summary>One run a caller asked for; exactly one of the two identities is set.</summary>
    /// <param name="AuthUserId">The session it was asked for, on the authenticated path.</param>
    /// <param name="PersonId">The person it was asked for, on the onboarding paths.</param>
    /// <param name="Loans">The loans an onboarding path handed it.</param>
    /// <param name="Property">The property the registration handed it.</param>
    /// <param name="Request">The whole case the authenticated path handed it.</param>
    /// <param name="Calculation">The calculation the calculation step handed it to store.</param>
    internal sealed record RequestedRun(
        Guid? AuthUserId,
        Guid? PersonId,
        IReadOnlyList<OnboardingLoan>? Loans,
        CalculatorProperty? Property,
        RefinancingRequest? Request,
        RefinancingOutcome.Calculated? Calculation = null);
}
