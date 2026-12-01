using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Selection;

namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>How many loans there are before and after the refinancing; shown, never stored.</summary>
/// <param name="Current">Every loan the calculation was given, of any category.</param>
/// <param name="New">The loans that stay, plus the new loan when any moves.</param>
public sealed record LoanCounts(int Current, int New)
{
    /// <summary>The loan counts of an engine result, through its high-risk plan.</summary>
    public static LoanCounts Of(RefinancingResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return Of(result.Profile(RiskProfile.High).Plan);
    }

    /// <summary>The plan's loan counts.</summary>
    public static LoanCounts Of(LoanPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        return new LoanCounts(
            plan.Loans.Count,
            plan.Loans.Count(loan => loan != LoanDecision.Moved) + (plan.Loans.Contains(LoanDecision.Moved) ? 1 : 0));
    }
}
