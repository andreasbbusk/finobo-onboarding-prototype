namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>The payment on a loan repaid in equal monthly instalments.</summary>
public static class Annuity
{
    /// <summary>The level monthly payment that repays the principal; zero with no principal or no term.</summary>
    /// <param name="ratePercent">The yearly rate in percent, so 4 means 4 %.</param>
    public static decimal MonthlyPayment(decimal principal, decimal ratePercent, int years)
    {
        if (principal <= 0m || years <= 0)
        {
            return 0m;
        }

        var months = MonthlyRate.MonthsIn(years);
        var monthlyRate = MonthlyRate.FromPercent(ratePercent);

        // A rate too small for decimal rounds to zero here, and the growth would then divide by zero.
        if (monthlyRate <= 0m)
        {
            return principal / months;
        }

        var growth = DecimalPower.Of(1m + monthlyRate, months);

        // Dividing first keeps a ten-billion principal at 100 % from overflowing decimal.
        return principal * monthlyRate * (growth / (growth - 1m));
    }

    /// <summary>The years, to the nearest whole and a half rounding up, a level monthly payment takes to repay the principal.</summary>
    /// <param name="ratePercent">The yearly rate in percent, so 4 means 4 %.</param>
    /// <returns>
    /// 0 with no principal; null where the payment never repays it, being no more than the first month's interest.
    /// </returns>
    public static int? YearsToRepay(decimal principal, decimal ratePercent, decimal monthlyPayment)
    {
        if (principal <= 0m)
        {
            return 0;
        }

        var interest = MonthlyRate.InterestOn(principal, ratePercent);

        if (monthlyPayment <= interest)
        {
            return null;
        }

        var years = MonthsToRepay(principal, ratePercent, monthlyPayment, interest) / MonthlyRate.MonthsPerYear;

        // A term no int can count is past any loan's life, so it reads as never repaid rather than overflowing.
        return years < int.MaxValue ? (int)Rounding.Nearest((decimal)years) : null;
    }

    // decimal has no logarithm, and a term counts time rather than money, so the months are a double.
    private static double MonthsToRepay(decimal principal, decimal ratePercent, decimal monthlyPayment, decimal interest)
    {
        var monthlyRate = MonthlyRate.FromPercent(ratePercent);

        // Divided as doubles, since a tiny payment overflows the quotient in decimal.
        if (monthlyRate <= 0m)
        {
            return (double)principal / (double)monthlyPayment;
        }

        return Math.Log((double)(monthlyPayment / (monthlyPayment - interest))) / Math.Log((double)(1m + monthlyRate));
    }
}
