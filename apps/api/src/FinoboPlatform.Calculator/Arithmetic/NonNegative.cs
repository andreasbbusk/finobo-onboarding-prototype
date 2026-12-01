namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>Differences that stop at zero rather than go below it.</summary>
public static class NonNegative
{
    /// <summary>The amount less <paramref name="less"/>, or zero when that would be negative.</summary>
    public static decimal Difference(decimal amount, decimal less) => decimal.Max(0m, amount - less);
}
