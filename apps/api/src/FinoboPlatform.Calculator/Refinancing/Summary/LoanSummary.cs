namespace FinoboPlatform.Calculator.Refinancing.Summary;

/// <summary>One loan today against its share of a profile's new loan, in whole kroner.</summary>
/// <param name="NewMonthlyPayment">The profile's first monthly payment on the loan's share of the new loan.</param>
public sealed record LoanSummary(decimal CurrentMonthlyPayment, decimal NewMonthlyPayment);
