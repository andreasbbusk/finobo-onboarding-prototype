using FinoboPlatform.Calculator.Arithmetic;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class DisplayRoundingTests
{
    public static TheoryData<decimal, decimal> NoiseAroundAHalf => new()
    {
        // 450,840 at 5 % a month, as decimal computes it from an interpolated bond price.
        { 1_878.4999999999999999999999999m, 1_879m },
        { 0.4999999999999999999999999999m, 1m },
        { 2.5000000000000000000000000001m, 3m },
    };

    public static TheoryData<decimal, decimal> SignificantDigits => new()
    {
        { 0.4999999999m, 0m },
        { 0.49999999994m, 0m },
        { -2.5m, -2m },
    };

    public static TheoryData<decimal, decimal> Fractions => new()
    {
        { 2m / 3m, 0.6667m },
        { 0.12345m, 0.1235m },
        { 0.12344999999999m, 0.1235m },
        { 1_000_000m / 972_000m, 1.0288m },
    };

    [Theory]
    [MemberData(nameof(NoiseAroundAHalf))]
    public void Reads_noise_past_10_decimal_places_as_the_half_it_is(decimal value, decimal shown) =>
        Assert.Equal(shown, DisplayRounding.Nearest(value));

    [Theory]
    [MemberData(nameof(SignificantDigits))]
    public void Keeps_the_whole_number_rule_for_digits_within_10_places(decimal value, decimal shown) =>
        Assert.Equal(shown, DisplayRounding.Nearest(value));

    // 5,000 / 3 is stored a hair high, so three of it land just above 5,000.
    [Fact]
    public void Rounds_up_to_the_thousand_without_the_noise_so_three_of_5000_over_3_stay_5000()
    {
        var threeParts = 5_000m / 3m * 3m;

        Assert.True(threeParts > 5_000m);
        Assert.Equal(5_000m, DisplayRounding.UpToThousand(threeParts));
    }

    [Fact]
    public void Still_rounds_a_real_krone_past_the_thousand_up_to_the_next_one() =>
        Assert.Equal(4_000m, DisplayRounding.UpToThousand(3_001m));

    [Theory]
    [MemberData(nameof(Fractions))]
    public void Rounds_a_fraction_to_the_nearest_ten_thousandth_with_ties_up_and_above_1_as_it_is(
        decimal value,
        decimal shown) =>
        Assert.Equal(shown, DisplayRounding.NearestTenThousandth(value));

    [Fact]
    public void Keeps_a_ratio_too_large_to_scale_by_10_000_as_it_is() =>
        Assert.Equal(decimal.MaxValue, DisplayRounding.NearestTenThousandth(decimal.MaxValue));
}
