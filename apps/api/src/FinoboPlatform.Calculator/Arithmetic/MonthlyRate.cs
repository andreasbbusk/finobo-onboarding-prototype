namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>Monthly rates, interest and months from a yearly rate in percent and a term in years.</summary>
public static class MonthlyRate
{
    /// <summary>The months a yearly rate is spread over.</summary>
    public const int MonthsPerYear = 12;

    /// <summary>The monthly share of a yearly percent, so 4 gives 4 / 100 / 12.</summary>
    public static decimal FromPercent(decimal ratePercent) => Percent.AsFraction(ratePercent) / MonthsPerYear;

    // Multiplying first keeps an exact half krone exact; a rounded monthly rate would land just below it.
    /// <summary>One month's interest on an amount at a yearly percent.</summary>
    public static decimal InterestOn(decimal amount, decimal ratePercent) =>
        Percent.Of(amount, ratePercent) / MonthsPerYear;

    /// <summary>Whether an amount at a yearly percent accrues interest, which takes both to be positive.</summary>
    public static bool ChargesInterest(decimal amount, decimal ratePercent) => amount > 0m && ratePercent > 0m;

    /// <summary>The months in a term of whole years.</summary>
    public static int MonthsIn(int years) => years * MonthsPerYear;
}
