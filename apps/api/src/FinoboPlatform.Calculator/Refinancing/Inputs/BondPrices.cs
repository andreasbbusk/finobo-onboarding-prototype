namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>Real redemption prices for some of the loans, each keyed by its loan's position in the input.</summary>
public sealed class BondPrices
{
    /// <summary>The prices as given; a loan with no entry has no real price.</summary>
    /// <param name="pricesByLoanPosition">Each price per 100 of principal, by its loan's zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException">A position is negative, or a price is not above zero.</exception>
    public BondPrices(IReadOnlyDictionary<int, decimal> pricesByLoanPosition)
    {
        ArgumentNullException.ThrowIfNull(pricesByLoanPosition);

        foreach (var (position, price) in pricesByLoanPosition)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(position, nameof(pricesByLoanPosition));
            _ = BondPriceTable.CheckedPrice(price, nameof(pricesByLoanPosition));
        }

        PricesByLoanPosition = new Dictionary<int, decimal>(pricesByLoanPosition).AsReadOnly();
    }

    /// <summary>Each price per 100 of principal, keyed by the loan's zero-based position.</summary>
    public IReadOnlyDictionary<int, decimal> PricesByLoanPosition { get; }
}
