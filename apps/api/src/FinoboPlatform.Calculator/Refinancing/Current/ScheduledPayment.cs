using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing.Current.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Current;

/// <summary>
/// The payment the customer stated for a loan, or else the one its own terms schedule: its interest if interest-only,
/// else its annuity.
/// </summary>
public sealed class ScheduledPayment : ICurrentPaymentModel
{
    /// <inheritdoc/>
    public IReadOnlyList<decimal> MonthlyPayments(IReadOnlyList<ExistingLoan> loans) =>
        [.. loans.Select(MonthlyPayment)];

    // No discard arm, so a new repayment kind fails the build here until someone decides its payment.
    // ExistingLoan refuses a loan with neither a stated payment nor a term, so the term is there when read.
    private static decimal MonthlyPayment(ExistingLoan loan) =>
        loan.MonthlyPayment ?? loan.Repayment switch
        {
            Repayment.InterestOnly => InterestOnly.MonthlyPayment(loan.RemainingDebt, loan.RatePercent),
            Repayment.Amortising => Annuity.MonthlyPayment(loan.RemainingDebt, loan.RatePercent, loan.RemainingTermYears!.Value),
        };
}
