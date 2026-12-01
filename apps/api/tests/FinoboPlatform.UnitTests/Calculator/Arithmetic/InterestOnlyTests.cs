using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.UnitTests.Support;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class InterestOnlyTests
{
    // A month's interest worked in double precision, hence a relative 1e-9 and not exact equality.
    public static TheoryData<decimal, decimal, decimal> FrozenPayments => new()
    {
        { 2_000_000m, 4m, 6666.666666666667m },
        { 1_500_000m, 4.5m, 5625m },
        { 1_500_000m, 4m, 5000m },
        { 1_820_000m, 3.5m, 5308.333333333333m },
        { 2_398_990m, 3.5m, 6997.054166666666m },
        { 1_200_000m, 6m, 6000m },
    };

    [Theory]
    [MemberData(nameof(FrozenPayments))]
    public void Matches_the_frozen_payments_to_a_relative_billionth(
        decimal principal,
        decimal ratePercent,
        decimal expected) =>
        DecimalAssertions.RelativelyClose(expected, InterestOnly.MonthlyPayment(principal, ratePercent), 1e-9m);

    [Fact]
    public void An_exact_half_krone_stays_exact_so_2_000_250_at_4_percent_is_6667_5() =>
        Assert.Equal(6667.5m, InterestOnly.MonthlyPayment(2_000_250m, 4m));

    [Fact]
    public void No_principal_costs_nothing()
    {
        Assert.Equal(0m, InterestOnly.MonthlyPayment(0m, 4m));
        Assert.Equal(0m, InterestOnly.MonthlyPayment(-1m, 4m));
    }

    [Fact]
    public void No_positive_rate_costs_nothing()
    {
        Assert.Equal(0m, InterestOnly.MonthlyPayment(1_000_000m, 0m));
        Assert.Equal(0m, InterestOnly.MonthlyPayment(1_000_000m, -1m));
    }
}
