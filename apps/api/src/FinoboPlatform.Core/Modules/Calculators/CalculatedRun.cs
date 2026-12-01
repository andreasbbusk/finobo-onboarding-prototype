using FinoboPlatform.Calculator.Refinancing.Summary;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;

namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>A calculated run with everything its storage holds.</summary>
/// <param name="LoanIds">
/// The stored loan behind each calculated loan, in the order they were calculated; empty where the loans were sent
/// rather than stored.
/// </param>
/// <param name="Calculation">The engine's input and result.</param>
/// <param name="Summary">The result in whole kroner.</param>
public sealed record CalculatedRun(
    IReadOnlyList<Guid> LoanIds,
    RefinancingOutcome.Calculated Calculation,
    RefinancingSummary Summary)
{
    /// <summary>The summary's headline figures, which the run shows and stores.</summary>
    public RefinancingFigures Figures => RefinancingFigures.Of(Summary);

    /// <summary>The run over a calculation, with its summary taken from its result.</summary>
    public static CalculatedRun Of(IReadOnlyList<Guid> loanIds, RefinancingOutcome.Calculated calculation)
    {
        ArgumentNullException.ThrowIfNull(calculation);

        return new CalculatedRun(loanIds, calculation, RefinancingSummary.Of(calculation.Result));
    }
}
