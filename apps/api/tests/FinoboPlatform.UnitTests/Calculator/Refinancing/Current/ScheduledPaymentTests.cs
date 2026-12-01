using FinoboPlatform.Calculator.Refinancing.Current;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.UnitTests.Support;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Current;

public sealed class ScheduledPaymentTests
{
    private static readonly ScheduledPayment Model = new();

    public static TheoryData<int> AnyTerm => new() { 1, 25, 50 };

    public static TheoryData<decimal> StatedPayments => new() { 0m, 4_321.5m };

    // The approved spec works example 1's loans out to 10,522.62, 1,400.00 and 2,967.54 a month.
    public static TheoryData<LoanCategory, Repayment, decimal, int, decimal, decimal> ExampleOneLoans => new()
    {
        { LoanCategory.Mortgage, Repayment.Amortising, 5m, 25, 1_800_000m, 10_522.62m },
        { LoanCategory.Mortgage, Repayment.InterestOnly, 4.2m, 20, 400_000m, 1_400.00m },
        { LoanCategory.BankLoan, Repayment.Amortising, 7.5m, 10, 250_000m, 2_967.54m },
    };

    [Theory]
    [MemberData(nameof(AnyTerm))]
    public void An_interest_only_loan_pays_a_months_interest_whatever_its_term_so_1_200_000_at_6_percent_is_6000(
        int years) =>
        Assert.Equal([6_000m], Model.MonthlyPayments([Loan(Repayment.InterestOnly, 6m, years, 1_200_000m)]));

    [Fact]
    public void An_amortising_loan_pays_its_annuity_over_the_remaining_term_so_1_200_000_at_0_percent_is_10_000_over_10_years_and_5000_over_20()
    {
        ExistingLoan[] loans =
        [
            Loan(Repayment.Amortising, 0m, 10, 1_200_000m),
            Loan(Repayment.Amortising, 0m, 20, 1_200_000m),
        ];

        Assert.Equal([10_000m, 5_000m], Model.MonthlyPayments(loans));
    }

    // The annuity formula worked in double precision, hence a relative 1e-9.
    [Fact]
    public void An_amortising_loan_of_2_000_000_at_5_percent_over_25_years_matches_the_frozen_11691_80() =>
        DecimalAssertions.RelativelyClose(
            11691.800830159604m,
            Model.MonthlyPayments([Loan(Repayment.Amortising, 5m, 25, 2_000_000m)])[0],
            1e-9m);

    [Fact]
    public void Pays_for_each_loan_in_the_order_given()
    {
        ExistingLoan[] loans =
        [
            Loan(Repayment.Amortising, 0m, 10, 1_200_000m),
            Loan(Repayment.InterestOnly, 6m, 30, 1_200_000m),
            Loan(Repayment.Amortising, 0m, 20, 1_200_000m),
        ];

        Assert.Equal([10_000m, 6_000m, 5_000m], Model.MonthlyPayments(loans));
    }

    [Fact]
    public void Pays_nothing_for_no_loans() => Assert.Empty(Model.MonthlyPayments([]));

    // Its interest alone would be 6,000.
    [Theory]
    [MemberData(nameof(StatedPayments))]
    public void A_loan_with_a_stated_payment_pays_exactly_that(decimal payment) =>
        Assert.Equal(
            [payment],
            Model.MonthlyPayments(
                [new ExistingLoan(LoanCategory.CarLoan, RateType.Variable, Repayment.Amortising, 6m, null, 1_200_000m, payment)]));

    [Theory]
    [MemberData(nameof(ExampleOneLoans))]
    public void Matches_example_1s_current_payments_to_two_decimals(
        LoanCategory category,
        Repayment repayment,
        decimal ratePercent,
        int years,
        decimal debt,
        decimal expected)
    {
        var loan = new ExistingLoan(category, RateType.Fixed, repayment, ratePercent, years, debt);

        Assert.Equal(expected, decimal.Round(Model.MonthlyPayments([loan])[0], 2));
    }

    private static ExistingLoan Loan(Repayment repayment, decimal ratePercent, int years, decimal debt) =>
        new(LoanCategory.Mortgage, RateType.Fixed, repayment, ratePercent, years, debt);
}
