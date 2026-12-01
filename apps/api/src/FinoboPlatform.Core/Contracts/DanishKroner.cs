namespace FinoboPlatform.Core.Contracts;

/// <summary>The kroner bounds shared by contracts that persist amounts in <c>numeric(12,2)</c>.</summary>
public static class DanishKroner
{
    /// <summary>The largest whole-kroner amount a <c>numeric(12,2)</c> column holds.</summary>
    public const decimal MaximumAmount = 9_999_999_999m;

    /// <summary>
    /// <see cref="MaximumAmount"/> for <c>[Range]</c>, which cannot take a decimal. This
    /// integer is inside a double's exact range, so the values are identical.
    /// </summary>
    public const double MaximumAmountBound = (double)MaximumAmount;

    /// <summary>The most decimals an amount carries: øre, as a <c>numeric(12,2)</c> column holds.</summary>
    public const int Decimals = 2;
}
