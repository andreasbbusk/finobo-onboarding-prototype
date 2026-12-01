using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Profiles;

public sealed class InterestOnlyBenchmarkProfileTests
{
    private static readonly InterestOnlyBenchmarkProfile Profile = new();

    [Fact]
    public void Is_the_high_risk_profile() => Assert.Equal(RiskProfile.High, Profile.Risk);

    [Fact]
    public void Schedules_30_years_at_the_benchmark_rate_with_the_first_10_interest_only() =>
        Assert.Equal(
            new PaymentSchedule(1_820_000m, 3.5m, 30, 10),
            Profile.Schedule(1_820_000m, TestMarkets.At(3.5m)));

    [Fact]
    public void Pays_interest_only_on_the_new_debt_so_1_575_000_at_4_percent_is_5250_a_month() =>
        Assert.Equal(5_250m, Profile.Schedule(1_575_000m, TestMarkets.At(4m)).InitialMonthlyPayment);
}
