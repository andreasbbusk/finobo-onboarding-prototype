using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.Calculator.Refinancing.Selection.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A selection that answers every call with the decisions it was given, and keeps what it was last asked.</summary>
internal sealed class ScriptedLoanSelection(params LoanDecision[] decisions) : ILoanSelection
{
    /// <summary>The loans the last call was given; empty before the first.</summary>
    public IReadOnlyList<PricedLoan> AskedLoans { get; private set; } = [];

    /// <summary>The lending limit the last call was given.</summary>
    public decimal AskedLendingLimit { get; private set; }

    /// <inheritdoc/>
    public LoanPlan Plan(IReadOnlyList<PricedLoan> loans, decimal lendingLimit)
    {
        AskedLoans = loans;
        AskedLendingLimit = lendingLimit;

        return new LoanPlan(decisions, Room: 0m);
    }
}
