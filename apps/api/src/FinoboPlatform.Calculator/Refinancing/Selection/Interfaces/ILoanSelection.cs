namespace FinoboPlatform.Calculator.Refinancing.Selection.Interfaces;

/// <summary>Decides which loans one profile moves into its new loan and which stay as they are.</summary>
public interface ILoanSelection
{
    /// <summary>One decision per loan, in the order the loans were given, and the room the plan leaves.</summary>
    /// <param name="loans">Each loan with its share of the new loan and the profile's prices for it.</param>
    /// <param name="lendingLimit">The most the new loan and the mortgages that stay may owe together, in kroner.</param>
    LoanPlan Plan(IReadOnlyList<PricedLoan> loans, decimal lendingLimit);
}
