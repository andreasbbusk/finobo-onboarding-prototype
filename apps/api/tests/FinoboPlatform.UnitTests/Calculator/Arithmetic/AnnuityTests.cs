using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.UnitTests.Support;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class AnnuityTests
{
    // The annuity formula worked in double precision, hence a relative 1e-9 and not exact equality.
    public static TheoryData<decimal, decimal, int, decimal> FrozenPayments => new()
    {
        { 2_000_000m, 5m, 25, 11691.800830159604m },
        { 2_000_000m, 4m, 30, 9548.305909309076m },
        { 1_500_000m, 4m, 30, 7161.229431981807m },
        { 1_000_000m, 4m, 30, 4774.152954654538m },
        { 2_000_000m, 2.5m, 25, 8972.334681532082m },
        { 1_820_000m, 4.2m, 30, 8900.112561586104m },
        { 2_450_000m, 4m, 30, 11696.674738903617m },
        { 2_398_990m, 4.2m, 30, 11731.473095670026m },
    };

    [Theory]
    [MemberData(nameof(FrozenPayments))]
    public void Matches_the_frozen_payments_to_a_relative_billionth(
        decimal principal,
        decimal ratePercent,
        int years,
        decimal expected) =>
        DecimalAssertions.RelativelyClose(expected, Annuity.MonthlyPayment(principal, ratePercent, years), 1e-9m);

    [Fact]
    public void No_principal_costs_nothing()
    {
        Assert.Equal(0m, Annuity.MonthlyPayment(0m, 5m, 25));
        Assert.Equal(0m, Annuity.MonthlyPayment(-1m, 5m, 25));
    }

    [Fact]
    public void A_term_of_zero_years_costs_nothing() =>
        Assert.Equal(0m, Annuity.MonthlyPayment(500_000m, 5m, 0));

    [Fact]
    public void At_zero_percent_or_below_the_principal_is_spread_evenly_over_the_months()
    {
        Assert.Equal(10_000m, Annuity.MonthlyPayment(1_200_000m, 0m, 10));
        Assert.Equal(10_000m, Annuity.MonthlyPayment(1_200_000m, -1m, 10));
    }

    [Fact]
    public void A_rate_too_small_for_decimal_is_spread_evenly_rather_than_divided_by_zero() =>
        Assert.Equal(10_000m, Annuity.MonthlyPayment(1_200_000m, 0.0000000000000000000000000001m, 10));

    // Growth reaches about 7.2e20, so the payment is the month's interest to within 1e-20.
    [Fact]
    public void Ten_billion_at_a_hundred_percent_over_fifty_years_does_not_overflow() =>
        DecimalAssertions.RelativelyClose(
            9_999_999_999m / 12m,
            Annuity.MonthlyPayment(9_999_999_999m, 100m, 50),
            1e-9m);

    // 100 % over 50 years puts the payment within 1e-20 of the interest.
    public static TheoryData<decimal, decimal, int> WholeYearTerms => new()
    {
        { 2_000_000m, 5m, 25 },
        { 150_000m, 7.9m, 5 },
        { 80_000m, 0m, 12 },
        { 9_999_999_999m, 100m, 50 },
    };

    public static TheoryData<decimal> PaymentsWithinTheFirstMonthsInterest => new() { 0m, 5_999.99m, 6_000m };

    [Theory]
    [MemberData(nameof(WholeYearTerms))]
    public void The_payment_for_a_whole_number_of_years_repays_the_loan_in_that_many(
        decimal principal,
        decimal ratePercent,
        int years) =>
        Assert.Equal(years, Annuity.YearsToRepay(principal, ratePercent, Annuity.MonthlyPayment(principal, ratePercent, years)));

    [Fact]
    public void At_zero_percent_1_200_000_repaid_at_10_000_a_month_takes_10_years() =>
        Assert.Equal(10, Annuity.YearsToRepay(1_200_000m, 0m, 10_000m));

    [Theory]
    [InlineData(0)]
    [InlineData(5_000)]
    public void No_principal_takes_0_years_whatever_the_payment(int monthlyPayment) =>
        Assert.Equal(0, Annuity.YearsToRepay(0m, 6m, monthlyPayment));

    // 1,200,000 at 6 % costs 6,000 a month in interest alone.
    [Theory]
    [MemberData(nameof(PaymentsWithinTheFirstMonthsInterest))]
    public void A_payment_no_more_than_the_first_months_interest_never_repays_so_has_no_term(decimal monthlyPayment) =>
        Assert.Null(Annuity.YearsToRepay(1_200_000m, 6m, monthlyPayment));

    // 599 and 600 at 100 a month take 5.99 and 6 months.
    [Fact]
    public void Under_half_a_year_rounds_to_0_and_half_a_year_rounds_up_to_1()
    {
        Assert.Equal(0, Annuity.YearsToRepay(599m, 0m, 100m));
        Assert.Equal(1, Annuity.YearsToRepay(600m, 0m, 100m));
    }

    // 100 a month above the interest on 1,200,000 at 6 % takes about 68.7 years.
    [Fact]
    public void A_term_over_50_years_is_kept_as_worked_out() =>
        Assert.Equal(69, Annuity.YearsToRepay(1_200_000m, 6m, 6_100m));

    [Fact]
    public void A_term_too_long_for_an_int_has_no_term() =>
        Assert.Null(Annuity.YearsToRepay(9_999_999_999m, 0m, 0.01m));
}
