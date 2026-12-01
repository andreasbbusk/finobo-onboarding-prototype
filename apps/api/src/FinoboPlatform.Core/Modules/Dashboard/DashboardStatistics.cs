using FinoboPlatform.Core.Modules.Loans;
using CalculatorArithmetic = FinoboPlatform.Calculator.Arithmetic;

namespace FinoboPlatform.Core.Modules.Dashboard;

/// <summary>
/// The four headline figures, each null where its source is absent rather than zero. A pure
/// function of the caller's loans and valuations.
/// </summary>
/// <param name="TotalDebt">Kroner owed across their live loans.</param>
/// <param name="AverageInterestRate">Their interest rate, weighted by debt.</param>
/// <param name="PropertyValue">Their newest valuation.</param>
/// <param name="LoanToValue">Debt as a fraction of that valuation.</param>
public sealed record DashboardStatistics(
    decimal? TotalDebt,
    decimal? AverageInterestRate,
    decimal? PropertyValue,
    decimal? LoanToValue)
{
    /// <summary>The four figures <paramref name="loans"/> and <paramref name="valuations"/> support.</summary>
    public static DashboardStatistics Of(
        IReadOnlyList<Loan> loans,
        IReadOnlyList<PropertyValuation> valuations)
    {
        ArgumentNullException.ThrowIfNull(loans);
        ArgumentNullException.ThrowIfNull(valuations);

        var totalDebt = TotalDebtOf(loans);
        var propertyValue = valuations
            .MaxBy(valuation => (valuation.RecordedAt, valuation.Id))
            ?.Value;

        return new DashboardStatistics(
            totalDebt,
            WeightedRateOf(loans),
            propertyValue,
            LoanToValueOf(totalDebt, propertyValue));
    }

    // No loans answers null, and loans with no recorded debt answer their sum, maybe 0, so a client
    // can tell "owes nothing on record" from "has no loans on record".
    private static decimal? TotalDebtOf(IReadOnlyList<Loan> loans) =>
        loans.Count == 0 ? null : loans.Sum(loan => loan.RemainingDebt ?? 0m);

    /// <summary>
    /// The interest rate weighted by debt, which is the rate the caller actually pays — an
    /// unweighted mean would let a 50 000 kr. car loan pull as hard as a 2 m. kr. mortgage.
    /// </summary>
    // Only loans with both a positive debt and a rate count: a rate with no debt has no weight, and a
    // debt with no rate would count as borrowed at 0 %.
    private static decimal? WeightedRateOf(IReadOnlyList<Loan> loans) =>
        CalculatorArithmetic.WeightedMean.Of(
            loans.Where(loan => loan.RemainingDebt > 0 && loan.InterestRate is not null),
            loan => loan.InterestRate!.Value,
            loan => loan.RemainingDebt!.Value);

    // The alias is needed because the LoanToValue property hides the calculator's type of that name.
    private static decimal? LoanToValueOf(decimal? totalDebt, decimal? propertyValue) =>
        totalDebt is { } debt && propertyValue is { } value ? CalculatorArithmetic.LoanToValue.Of(debt, value) : null;
}
