using FinoboPlatform.Calculator.Refinancing.Conversion.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Conversion;

/// <summary>Buys back each priced loan at its real price, and converts the rest as another conversion does.</summary>
public sealed class BondPriceConversion : IDebtConversion
{
    private readonly BondPrices _prices;

    private readonly IDebtConversion _unpricedConversion;

    /// <summary>A conversion that prefers a loan's real price to <paramref name="unpricedConversion"/>'s.</summary>
    /// <param name="unpricedConversion">Converts the loans with no price, and sets the price of the sum.</param>
    public BondPriceConversion(BondPrices prices, IDebtConversion unpricedConversion)
    {
        ArgumentNullException.ThrowIfNull(prices);
        ArgumentNullException.ThrowIfNull(unpricedConversion);

        _prices = prices;
        _unpricedConversion = unpricedConversion;
    }

    /// <inheritdoc/>
    public DebtConversionOutcome Convert(IReadOnlyList<ExistingLoan> loans, MarketAssumptions market)
    {
        var unpriced = _unpricedConversion.Convert(loans, market);

        IReadOnlyList<decimal> loanBondPrices =
        [
            .. Enumerable.Range(0, loans.Count).Select(position =>
                _prices.PricesByLoanPosition.TryGetValue(position, out var price)
                    ? price
                    : unpriced.LoanBondPrices[position]),
        ];

        // The sum is still priced as the replaced conversion prices it. How bond prices apply is open with the
        // business (K1), so this stays as it is.
        return DebtConversionOutcome.Consolidated(loans, loanBondPrices, unpriced.ConsolidationBondPrice);
    }
}
