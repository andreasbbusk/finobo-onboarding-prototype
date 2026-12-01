using FinoboPlatform.Calculator.Refinancing.Current.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Current;

/// <summary>What the customer pays today, across every existing loan.</summary>
/// <param name="LoanMonthlyPayments">What each loan costs each month today, unrounded, in the order given.</param>
/// <param name="MonthlyPayment">What every loan together costs each month today, unrounded.</param>
public sealed record CurrentPosition(IReadOnlyList<decimal> LoanMonthlyPayments, decimal MonthlyPayment)
{
    /// <summary>The loans as they stand today, each paying what the model says.</summary>
    /// <exception cref="ArgumentException">The model does not return one payment per loan.</exception>
    public static CurrentPosition Of(IReadOnlyList<ExistingLoan> loans, ICurrentPaymentModel paymentModel)
    {
        var payments = paymentModel.MonthlyPayments(loans);

        if (payments.Count != loans.Count)
        {
            throw new ArgumentException("The payment model must return one payment per loan.", nameof(paymentModel));
        }

        return new CurrentPosition(payments, payments.Sum());
    }
}
