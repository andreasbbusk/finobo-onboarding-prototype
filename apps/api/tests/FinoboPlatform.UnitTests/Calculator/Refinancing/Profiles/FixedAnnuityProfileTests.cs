using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Profiles;

public sealed class FixedAnnuityProfileTests
{
    public static TheoryData<decimal> RatesOutsideTheRange => new() { -0.01m, 100.01m };

    [Fact]
    public void Is_the_low_risk_profile() => Assert.Equal(RiskProfile.Low, new FixedAnnuityProfile(4m).Risk);

    [Fact]
    public void Schedules_one_30_year_annuity_at_its_own_rate_rather_than_the_benchmark() =>
        Assert.Equal(
            PaymentSchedule.Annuity(2_450_000m, 4.2m, 30),
            new FixedAnnuityProfile(4.2m).Schedule(2_450_000m, TestMarkets.At(3.5m)));

    [Theory]
    [MemberData(nameof(RatesOutsideTheRange))]
    public void A_rate_outside_0_to_100_percent_is_refused(decimal ratePercent) =>
        Assert.Throws<ArgumentOutOfRangeException>(nameof(ratePercent), () => new FixedAnnuityProfile(ratePercent));
}
