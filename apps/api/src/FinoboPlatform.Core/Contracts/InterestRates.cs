namespace FinoboPlatform.Core.Contracts;

/// <summary>The decimals shared by contracts that carry an annual interest rate in percent.</summary>
public static class InterestRates
{
    /// <summary>The most decimals a rate carries, as its <c>numeric(10,4)</c> column holds.</summary>
    public const int Decimals = 4;
}
