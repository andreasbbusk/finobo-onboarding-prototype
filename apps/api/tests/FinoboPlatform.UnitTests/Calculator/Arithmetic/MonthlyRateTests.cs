using FinoboPlatform.Calculator.Arithmetic;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class MonthlyRateTests
{
    [Fact]
    public void Four_percent_a_year_is_four_twelve_hundredths_a_month() =>
        Assert.Equal(0.0033333333333333333333333333m, MonthlyRate.FromPercent(4m));

    [Fact]
    public void Zero_percent_is_nothing_a_month() =>
        Assert.Equal(0m, MonthlyRate.FromPercent(0m));

    [Fact]
    public void Five_percent_a_year_rounds_its_repeating_monthly_share_at_the_last_place() =>
        Assert.Equal(0.0041666666666666666666666667m, MonthlyRate.FromPercent(5m));

    [Fact]
    public void A_months_interest_on_1_200_000_at_6_percent_is_6000() =>
        Assert.Equal(6000m, MonthlyRate.InterestOn(1_200_000m, 6m));

    [Fact]
    public void A_months_interest_that_is_an_exact_half_krone_stays_exact() =>
        Assert.Equal(6667.5m, MonthlyRate.InterestOn(2_000_250m, 4m));

    [Fact]
    public void A_positive_amount_at_a_positive_rate_charges_interest() =>
        Assert.True(MonthlyRate.ChargesInterest(1m, 0.01m));

    [Theory]
    [InlineData(0, 4)]
    [InlineData(-1, 4)]
    [InlineData(1_000_000, 0)]
    [InlineData(1_000_000, -1)]
    public void No_positive_amount_or_no_positive_rate_charges_no_interest(int amount, int ratePercent) =>
        Assert.False(MonthlyRate.ChargesInterest(amount, ratePercent));

    [Fact]
    public void Thirty_years_is_360_months() =>
        Assert.Equal(360, MonthlyRate.MonthsIn(30));

    [Fact]
    public void Zero_years_is_no_months() =>
        Assert.Equal(0, MonthlyRate.MonthsIn(0));
}
