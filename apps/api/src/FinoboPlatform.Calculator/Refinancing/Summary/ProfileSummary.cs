using FinoboPlatform.Calculator.Refinancing.Profiles;

namespace FinoboPlatform.Calculator.Refinancing.Summary;

/// <summary>One new-loan profile as shown: amounts in whole kroner, the loan-to-value to 4 decimals.</summary>
/// <param name="MonthlyPayment">The new loan's first monthly payment plus what the loans that stay cost today.</param>
/// <param name="MonthlySavings">Today's payments less the profile's; never negative.</param>
/// <param name="YearlySavings">Twelve months of that saving, rounded up to the whole 1,000.</param>
/// <param name="NewDebt">The new loan's principal; 0 when the profile moves nothing.</param>
/// <param name="DebtReduction">How far the new principal is below what the moved loans owe.</param>
/// <param name="FreeEquity">The uplifted value less the new debt and the debt on the property that stays.</param>
/// <param name="LoanToValue">The new debt and the debt on the property that stays, over the uplifted value.</param>
/// <param name="Loans">Each loan on its own, in the order the loans were given.</param>
public sealed record ProfileSummary(
    RiskProfile Risk,
    decimal MonthlyPayment,
    decimal MonthlySavings,
    decimal YearlySavings,
    decimal NewDebt,
    decimal DebtReduction,
    decimal FreeEquity,
    decimal LoanToValue,
    IReadOnlyList<LoanSummary> Loans);
