namespace FinoboPlatform.Core.Contracts;

/// <summary>The decimal-place check every contract limit applies.</summary>
public static class DecimalPlaces
{
    /// <summary>Whether <paramref name="value"/> has at most <paramref name="decimals"/> decimals.</summary>
    public static bool AtMost(decimal value, int decimals) => decimal.Round(value, decimals) == value;
}
