using FinoboPlatform.Calculator.Refinancing.Conversion.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Conversion;

/// <summary>Buys back each fixed-rate mortgage at its bond price, then prices the sum at the benchmark rate.</summary>
public sealed class BondBuybackConsolidation : IDebtConversion
{
    /// <inheritdoc/>
    public DebtConversionOutcome Convert(IReadOnlyList<ExistingLoan> loans, MarketAssumptions market)
    {
        var prices = market.BondPriceTable;

        IReadOnlyList<decimal> loanBondPrices =
        [
            .. loans.Select(loan =>
                LoanCategoryFacts.IsBoughtBack(loan) ? prices.PriceAt(loan.RatePercent) : BondPriceTable.Par),
        ];

        // The sum is priced again, at the benchmark rate's price. How bond prices apply is open with the business
        // (K1), so this stays as it is; the configured empty table prices every loan and the sum at par.
        return DebtConversionOutcome.Consolidated(loans, loanBondPrices, prices.PriceAt(market.BenchmarkRatePercent));
    }
}
