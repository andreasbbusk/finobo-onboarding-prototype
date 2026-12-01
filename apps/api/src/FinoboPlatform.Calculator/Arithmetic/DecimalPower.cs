namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>Whole-number powers of a decimal, which the BCL offers only for double.</summary>
public static class DecimalPower
{
    /// <summary>The value raised to the exponent, by repeated squaring.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The exponent is negative.</exception>
    public static decimal Of(decimal value, int exponent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(exponent);

        var power = (exponent & 1) == 1 ? value : 1m;
        var square = value;
        exponent >>= 1;

        // Squaring only while bits remain: one square past the last bit overflows at 100 % over 600 months.
        while (exponent != 0)
        {
            square *= square;

            if ((exponent & 1) == 1)
            {
                power *= square;
            }

            exponent >>= 1;
        }

        return power;
    }
}
