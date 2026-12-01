using FinoboPlatform.Calculator.Arithmetic;

namespace FinoboPlatform.Calculator.Refinancing.Profiles;

/// <summary>A loan that pays only interest for its first years, then repays its principal as an annuity.</summary>
/// <param name="Principal">The amount borrowed, in kroner.</param>
/// <param name="RatePercent">The yearly rate in percent, so 4 means 4 %.</param>
/// <param name="TotalYears">The loan's whole term, interest-only years included.</param>
/// <param name="InterestOnlyYears">The years at the start that repay nothing; 0 for a plain annuity.</param>
public sealed record PaymentSchedule(decimal Principal, decimal RatePercent, int TotalYears, int InterestOnlyYears)
{
    /// <summary>A plain annuity, repaid from the first month.</summary>
    public static PaymentSchedule Annuity(decimal principal, decimal ratePercent, int years) =>
        new(principal, ratePercent, years, 0);

    /// <summary>The monthly payment while the loan repays nothing.</summary>
    public decimal InterestOnlyMonthlyPayment => InterestOnly.MonthlyPayment(Principal, RatePercent);

    /// <summary>The monthly payment once repayment starts, spread over at least one year.</summary>
    public decimal AmortisingMonthlyPayment =>
        Arithmetic.Annuity.MonthlyPayment(Principal, RatePercent, AmortisingTermYears);

    /// <summary>The first month's payment.</summary>
    public decimal InitialMonthlyPayment =>
        InterestOnlyYears > 0 ? InterestOnlyMonthlyPayment : AmortisingMonthlyPayment;

    private int AmortisingTermYears => int.Max(1, TotalYears - InterestOnlyYears);
}
