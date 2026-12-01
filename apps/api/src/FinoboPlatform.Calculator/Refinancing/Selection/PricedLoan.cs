using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;

namespace FinoboPlatform.Calculator.Refinancing.Selection;

/// <summary>One loan as a profile prices it: the loan, its share of the new loan, and its payment today and if moved.</summary>
/// <param name="NewDebtShare">
/// What the loan adds to the new loan's principal if moved: its bought-back debt at the consolidation price, unrounded.
/// </param>
public sealed record PricedLoan(ExistingLoan Loan, decimal NewDebtShare, LoanPosition Position);
