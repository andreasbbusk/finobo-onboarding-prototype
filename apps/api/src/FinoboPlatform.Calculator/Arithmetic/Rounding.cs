namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>The whole-number rounding rules every calculator shares.</summary>
public static class Rounding
{
    private const decimal Half = 0.5m;

    private const decimal Thousand = 1000m;

    // No MidpointRounding mode sends ties toward +∞, and adding a half can round away decimal's
    // last digit, so the fraction is compared instead.
    /// <summary>The nearest whole number, ties toward positive infinity, so -2.5 gives -2.</summary>
    public static decimal Nearest(decimal value)
    {
        var whole = decimal.Floor(value);

        return value - whole >= Half ? whole + 1m : whole;
    }

    /// <summary>The smallest multiple of 1,000 that is not below the value.</summary>
    public static decimal UpToThousand(decimal value) => decimal.Ceiling(value / Thousand) * Thousand;
}
