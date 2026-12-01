using System.Runtime.CompilerServices;

namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>One loan the customer has today.</summary>
/// <exception cref="ArgumentException">The loan has neither a term nor a stated payment.</exception>
/// <exception cref="ArgumentOutOfRangeException">
/// An enum names no member, the debt or the payment is negative, the rate lies outside 0 to 100 percent, or the term
/// outside 1 to 50 years.
/// </exception>
public sealed record ExistingLoan(
    LoanCategory LoanCategory,
    RateType RateType,
    Repayment Repayment,
    decimal RatePercent,
    int? RemainingTermYears,
    decimal RemainingDebt,
    decimal? MonthlyPayment = null)
{
    /// <summary>The shortest remaining term accepted, in years.</summary>
    public const int ShortestTermYears = 1;

    /// <summary>The longest remaining term accepted, in years.</summary>
    public const int LongestTermYears = 50;

    /// <summary>Who lent the money.</summary>
    public LoanCategory LoanCategory { get; } = DefinedValue.Checked(LoanCategory);

    /// <summary>Whether the rate is fixed or reset along the way.</summary>
    public RateType RateType { get; } = DefinedValue.Checked(RateType);

    /// <summary>Whether the loan repays its principal or pays only interest.</summary>
    public Repayment Repayment { get; } = DefinedValue.Checked(Repayment);

    /// <summary>The yearly rate in percent, interest plus any contribution, so 4 means 4 %.</summary>
    public decimal RatePercent { get; } = InputRange.Percentage(RatePercent);

    /// <summary>The years left until the loan is repaid, from 1 to 50, or null where its stated payment prices it.</summary>
    public int? RemainingTermYears { get; } = CheckedTerm(RemainingTermYears, MonthlyPayment);

    /// <summary>The principal still owed, in kroner.</summary>
    public decimal RemainingDebt { get; } = InputRange.NotNegative(RemainingDebt);

    /// <summary>What the customer says the loan costs each month, in kroner, or null where its terms price it.</summary>
    public decimal? MonthlyPayment { get; } =
        MonthlyPayment is { } payment ? InputRange.NotNegative(payment, nameof(MonthlyPayment)) : null;

    /// <summary>The principal still owed across the loans, in kroner.</summary>
    public static decimal TotalDebt(IReadOnlyList<ExistingLoan> loans) => loans.Sum(loan => loan.RemainingDebt);

    private static int? CheckedTerm(
        int? years,
        decimal? monthlyPayment,
        [CallerArgumentExpression(nameof(years))] string? paramName = null)
    {
        if (years is null && monthlyPayment is null)
        {
            throw new ArgumentException("A loan without a stated payment needs a term.", paramName);
        }

        if (years is null)
        {
            return null;
        }

        return InputRange.Within(years.Value, ShortestTermYears, LongestTermYears, paramName);
    }
}
