namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>The payment on a loan that pays its interest and repays nothing.</summary>
public static class InterestOnly
{
    /// <summary>One month's interest on the principal; zero with no principal or no positive rate.</summary>
    /// <param name="ratePercent">The yearly rate in percent, so 4 means 4 %.</param>
    public static decimal MonthlyPayment(decimal principal, decimal ratePercent) =>
        MonthlyRate.ChargesInterest(principal, ratePercent) ? MonthlyRate.InterestOn(principal, ratePercent) : 0m;
}
