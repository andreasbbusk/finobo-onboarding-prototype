using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

/// <summary>What became of a refinancing request: a calculation, or the reason there is none.</summary>
public abstract record RefinancingOutcome
{
    // Private, so cases are declared here. A record can still be derived through its copy constructor, so a
    // switch over the outcome needs a discard arm.
    private RefinancingOutcome()
    {
    }

    /// <summary>The calculation, for a request whose validation admits only what the engine takes.</summary>
    /// <exception cref="InvalidOperationException">The request was refused, so that validation has fallen behind the engine.</exception>
    public Calculated RequireCalculated() =>
        this as Calculated ?? throw new InvalidOperationException($"A validated request was refused: {this}.");

    /// <summary>The request was calculated; the engine input is kept so the run can be recomputed.</summary>
    /// <param name="Property">The property as the engine took it.</param>
    /// <param name="Loans">The loans as the engine took them, in the request's order.</param>
    /// <param name="AppliedDefaults">The defaults that filled the loans' gaps; empty when none did.</param>
    /// <param name="Result">What the engine worked out; its market is the one it assumed.</param>
    public sealed record Calculated(
        PropertyInput Property,
        IReadOnlyList<ExistingLoan> Loans,
        IReadOnlyList<AppliedDefault> AppliedDefaults,
        RefinancingResult Result) : RefinancingOutcome;

    /// <summary>The request's base data cannot be calculated.</summary>
    public sealed record NotCalculable(NotCalculableReason Reason) : RefinancingOutcome;
}
