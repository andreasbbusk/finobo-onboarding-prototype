using System.Runtime.CompilerServices;
using FinoboPlatform.Calculator.Arithmetic;

namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>Bond prices by coupon rate: linear between the listed rates, flat beyond them.</summary>
public sealed class BondPriceTable
{
    /// <summary>The price at which a bond is worth its principal.</summary>
    public const decimal Par = 100m;

    private readonly PiecewiseLinearCurve _prices;

    /// <summary>A table of the listed prices, in any order; with none, every price is par.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A rate lies outside 0 to 100, or a price is not above 0.</exception>
    /// <exception cref="ArgumentException">Two prices are listed for one rate.</exception>
    public BondPriceTable(IEnumerable<BondPricePoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        Points = [.. points];

        // Checked here, not on the point: a default point, rate 0 and price 0, never runs a constructor.
        foreach (var point in Points)
        {
            _ = InputRange.Percentage(point.RatePercent, nameof(points));
            _ = CheckedPrice(point.Price, nameof(points));
        }

        _prices = new PiecewiseLinearCurve(Points.Select(point => new CurvePoint(point.RatePercent, point.Price)), Par);
    }

    /// <summary>The prices as listed.</summary>
    public IReadOnlyList<BondPricePoint> Points { get; }

    /// <summary>The price of a bond with the given coupon rate.</summary>
    public decimal PriceAt(decimal ratePercent) => _prices.ValueAt(ratePercent);

    /// <summary>What a principal comes to at a price per 100 of it, so 1,000,000 at 98 is 980,000.</summary>
    public static decimal AmountAt(decimal principal, decimal price) => principal * price / Par;

    /// <summary>The price itself, once it is known to be above zero.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The price is zero or less.</exception>
    internal static decimal CheckedPrice(
        decimal price,
        [CallerArgumentExpression(nameof(price))] string? paramName = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price, paramName);

        return price;
    }
}
