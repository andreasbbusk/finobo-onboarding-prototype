namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>The rounding every figure shown to a customer goes through, so two shown figures always agree.</summary>
public static class DisplayRounding
{
    private const int SignificantDecimals = 10;

    private const decimal TenThousand = 10_000m;

    /// <summary>The nearest whole number of a computed amount, ties toward positive infinity.</summary>
    public static decimal Nearest(decimal value) => Rounding.Nearest(Significant(value));

    /// <summary>The nearest ten-thousandth of a computed fraction, ties toward positive infinity.</summary>
    public static decimal NearestTenThousandth(decimal value)
    {
        var significant = Significant(value);
        var whole = decimal.Truncate(significant);

        // Only the fraction is scaled, so a ratio near decimal.MaxValue cannot overflow.
        return whole + Rounding.Nearest((significant - whole) * TenThousand) / TenThousand;
    }

    /// <summary>The smallest multiple of 1,000 that is not below a computed amount.</summary>
    public static decimal UpToThousand(decimal value) => Rounding.UpToThousand(Significant(value));

    // Decimal division leaves noise in the last digits: a payment of 1,878.50 can land at 1,878.4999…, which would
    // round down. Rounding to 10 decimal places first removes it before the whole-number rule runs.
    private static decimal Significant(decimal value) => decimal.Round(value, SignificantDecimals);
}
