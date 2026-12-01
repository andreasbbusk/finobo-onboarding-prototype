using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Conversion;

/// <summary>What each existing loan's debt becomes if it is moved, and how the moved debts are priced together.</summary>
/// <param name="LoanBondPrices">The price each loan is bought back at, per 100 of principal, in the order given.</param>
/// <param name="LoanDebts">Each loan's debt once converted, unrounded, in the order the loans were given.</param>
/// <param name="ConsolidationBondPrice">The bond price applied to the sum of the converted debts moved.</param>
public sealed record DebtConversionOutcome(
    IReadOnlyList<decimal> LoanBondPrices,
    IReadOnlyList<decimal> LoanDebts,
    decimal ConsolidationBondPrice)
{
    /// <summary>Each loan bought back at its price, with the price the moved debts' sum is taken at.</summary>
    /// <exception cref="ArgumentException">There is not one price per loan.</exception>
    public static DebtConversionOutcome Consolidated(
        IReadOnlyList<ExistingLoan> loans,
        IReadOnlyList<decimal> loanBondPrices,
        decimal consolidationBondPrice)
    {
        if (loanBondPrices.Count != loans.Count)
        {
            throw new ArgumentException("A conversion must price every loan.", nameof(loanBondPrices));
        }

        IReadOnlyList<decimal> loanDebts =
            [.. loans.Select((loan, position) => BondPriceTable.AmountAt(loan.RemainingDebt, loanBondPrices[position]))];

        return new DebtConversionOutcome(loanBondPrices, loanDebts, consolidationBondPrice);
    }

    /// <summary>What converted debt of this amount adds to the new loan's principal, at the consolidation price.</summary>
    public decimal NewDebtFor(decimal loanDebt) => BondPriceTable.AmountAt(loanDebt, ConsolidationBondPrice);
}
