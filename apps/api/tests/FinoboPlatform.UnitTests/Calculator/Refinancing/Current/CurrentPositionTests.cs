using FinoboPlatform.Calculator.Refinancing.Current;
using FinoboPlatform.Calculator.Refinancing.Current.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Current;

public sealed class CurrentPositionTests
{
    private static readonly ScheduledPayment Model = new();

    private static readonly ExistingLoan[] SixThousandAndTenThousand =
    [
        new(LoanCategory.Mortgage, RateType.Fixed, Repayment.InterestOnly, 6m, 30, 1_200_000m),
        new(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 0m, 10, 1_200_000m),
    ];

    [Fact]
    public void Adds_up_each_loans_payment_so_6000_interest_only_and_a_10_000_annuity_cost_16_000_a_month()
    {
        var current = CurrentPosition.Of(SixThousandAndTenThousand, Model);

        Assert.Equal([6_000m, 10_000m], current.LoanMonthlyPayments);
        Assert.Equal(16_000m, current.MonthlyPayment);
    }

    [Fact]
    public void Refuses_a_payment_model_that_does_not_return_one_payment_per_loan() =>
        Assert.Throws<ArgumentException>(
            "paymentModel",
            () => CurrentPosition.Of(SixThousandAndTenThousand, new OnePaymentOnly()));

    /// <summary>A payment model that breaks its contract by returning one payment however many loans it gets.</summary>
    private sealed class OnePaymentOnly : ICurrentPaymentModel
    {
        /// <inheritdoc/>
        public IReadOnlyList<decimal> MonthlyPayments(IReadOnlyList<ExistingLoan> loans) => [1m];
    }
}
