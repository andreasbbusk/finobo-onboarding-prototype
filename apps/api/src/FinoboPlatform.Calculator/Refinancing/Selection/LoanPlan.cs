namespace FinoboPlatform.Calculator.Refinancing.Selection;

/// <summary>Which loans one profile moves into its new loan, and why each other loan stays.</summary>
/// <param name="Loans">One decision per loan, in the order the loans were given.</param>
/// <param name="Room">The lending limit less what the staying mortgages owe, never negative, unrounded.</param>
public sealed record LoanPlan(IReadOnlyList<LoanDecision> Loans, decimal Room)
{
    /// <summary>Whether the loan at the zero-based position is moved.</summary>
    public bool Moves(int position) => Loans[position] == LoanDecision.Moved;
}
