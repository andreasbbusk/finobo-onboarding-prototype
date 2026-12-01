using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Inputs;

public sealed class ExistingLoanTests
{
    public static TheoryData<decimal> RatesOutsideTheRange => new() { -0.01m, 100.01m };

    public static TheoryData<decimal> RatesAtTheEnds => new() { 0m, 100m };

    public static TheoryData<int> TermsOutsideTheRange => new() { 0, 51, -1 };

    public static TheoryData<int> TermsAtTheEnds => new() { 1, 50 };

    [Theory]
    [MemberData(nameof(RatesOutsideTheRange))]
    public void A_rate_outside_0_to_100_percent_is_refused(decimal ratePercent) =>
        Assert.Throws<ArgumentOutOfRangeException>("RatePercent", () => Loan(ratePercent, 25, 1_000_000m));

    [Theory]
    [MemberData(nameof(RatesAtTheEnds))]
    public void A_rate_of_0_or_100_percent_is_kept(decimal ratePercent) =>
        Assert.Equal(ratePercent, Loan(ratePercent, 25, 1_000_000m).RatePercent);

    [Theory]
    [MemberData(nameof(TermsOutsideTheRange))]
    public void A_term_outside_1_to_50_years_is_refused_so_a_loan_cannot_be_free_for_0_years(int years) =>
        Assert.Throws<ArgumentOutOfRangeException>("RemainingTermYears", () => Loan(4m, years, 1_000_000m));

    [Theory]
    [MemberData(nameof(TermsAtTheEnds))]
    public void A_term_of_1_or_50_years_is_kept(int years) =>
        Assert.Equal(years, Loan(4m, years, 1_000_000m).RemainingTermYears);

    [Fact]
    public void A_negative_debt_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>("RemainingDebt", () => Loan(4m, 25, -0.01m));

    [Fact]
    public void A_debt_of_0_is_kept() =>
        Assert.Equal(0m, Loan(4m, 25, 0m).RemainingDebt);

    [Fact]
    public void Totals_the_debt_across_the_loans_so_1_000_000_and_250_000_owe_1_250_000() =>
        Assert.Equal(1_250_000m, ExistingLoan.TotalDebt([Loan(4m, 25, 1_000_000m), Loan(7.5m, 10, 250_000m)]));

    [Fact]
    public void Owes_nothing_across_no_loans() =>
        Assert.Equal(0m, ExistingLoan.TotalDebt([]));

    [Fact]
    public void An_undefined_loan_category_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "LoanCategory",
            () => new ExistingLoan((LoanCategory)7, RateType.Fixed, Repayment.Amortising, 4m, 25, 1_000_000m));

    [Fact]
    public void An_undefined_rate_type_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "RateType",
            () => new ExistingLoan(LoanCategory.Mortgage, (RateType)7, Repayment.Amortising, 4m, 25, 1_000_000m));

    [Fact]
    public void An_undefined_repayment_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "Repayment",
            () => new ExistingLoan(LoanCategory.Mortgage, RateType.Fixed, (Repayment)7, 4m, 25, 1_000_000m));

    [Fact]
    public void Keeps_every_field_as_given()
    {
        var loan = new ExistingLoan(
            LoanCategory.BankLoan, RateType.Variable, Repayment.InterestOnly, 4.2m, 20, 400_000m);

        Assert.Equal(
            (LoanCategory.BankLoan, RateType.Variable, Repayment.InterestOnly),
            (loan.LoanCategory, loan.RateType, loan.Repayment));
        Assert.Equal((4.2m, 20, 400_000m), (loan.RatePercent, loan.RemainingTermYears, loan.RemainingDebt));
    }

    [Fact]
    public void A_loan_priced_at_its_stated_payment_needs_no_term()
    {
        var loan = new ExistingLoan(LoanCategory.CarLoan, RateType.Variable, Repayment.Amortising, 7.9m, null, 150_000m, 0m);

        Assert.Null(loan.RemainingTermYears);
        Assert.Equal(0m, loan.MonthlyPayment);
    }

    [Fact]
    public void A_loan_with_neither_a_term_nor_a_stated_payment_is_refused() =>
        Assert.Throws<ArgumentException>(
            "RemainingTermYears",
            () => new ExistingLoan(LoanCategory.CarLoan, RateType.Variable, Repayment.Amortising, 7.9m, null, 150_000m));

    [Fact]
    public void A_negative_stated_payment_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "MonthlyPayment",
            () => new ExistingLoan(LoanCategory.CarLoan, RateType.Variable, Repayment.Amortising, 7.9m, null, 150_000m, -0.01m));

    private static ExistingLoan Loan(decimal ratePercent, int years, decimal debt) =>
        new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, ratePercent, years, debt);
}
