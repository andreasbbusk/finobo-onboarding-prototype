using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing.Profiles;

namespace FinoboPlatform.Calculator.Refinancing.Summary;

/// <summary>A calculation's figures as the customer is shown them.</summary>
/// <param name="CurrentMonthlyPayment">What every loan together costs each month today.</param>
/// <param name="ConvertedLoanDebts">Each loan's debt once converted, in the order the loans were given.</param>
/// <param name="UpliftedValue">The property's value after its uplift.</param>
/// <param name="Profiles">One summary per new-loan profile, each on its own plan, in the result's order.</param>
public sealed record RefinancingSummary(
    decimal CurrentMonthlyPayment,
    IReadOnlyList<decimal> ConvertedLoanDebts,
    decimal UpliftedValue,
    IReadOnlyList<ProfileSummary> Profiles)
{
    /// <summary>
    /// The result rounded for display: the nearest krone, yearly savings up to the whole 1,000, and the loan-to-value
    /// to the nearest ten-thousandth.
    /// </summary>
    public static RefinancingSummary Of(RefinancingResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new RefinancingSummary(
            DisplayRounding.Nearest(result.Current.MonthlyPayment),
            [.. result.Conversion.LoanDebts.Select(DisplayRounding.Nearest)],
            DisplayRounding.Nearest(result.Property.UpliftedValue),
            [.. result.Profiles.Select(ProfileOf)]);
    }

    /// <summary>The summary of the profile with the given risk.</summary>
    /// <exception cref="InvalidOperationException">No profile, or more than one, has that risk.</exception>
    public ProfileSummary Profile(RiskProfile risk) => Profiles.Single(profile => profile.Risk == risk);

    // The yearly saving comes from the monthly one shown, so 0 a month never shows as 1,000 a year.
    private static ProfileSummary ProfileOf(ProfileOutcome profile)
    {
        var monthlySavings = DisplayRounding.Nearest(profile.MonthlySavings);

        return new(
            profile.Risk,
            DisplayRounding.Nearest(profile.MonthlyPayment),
            monthlySavings,
            DisplayRounding.UpToThousand(monthlySavings * MonthlyRate.MonthsPerYear),
            DisplayRounding.Nearest(profile.NewDebt),
            DisplayRounding.Nearest(profile.DebtReduction),
            DisplayRounding.Nearest(profile.Equity.FreeEquity),
            DisplayRounding.NearestTenThousandth(profile.Equity.LoanToValue),
            [.. profile.Loans.Select(LoanOf)]);
    }

    private static LoanSummary LoanOf(LoanPosition loan) =>
        new(loan.ShownCurrentMonthlyPayment, loan.ShownNewMonthlyPayment);
}
