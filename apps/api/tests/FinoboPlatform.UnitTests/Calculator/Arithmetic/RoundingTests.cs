using FinoboPlatform.Calculator.Arithmetic;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class RoundingTests
{
    public static TheoryData<decimal, decimal> Ties => new()
    {
        { 2.5m, 3m },
        { 0.5m, 1m },
        { -0.5m, 0m },
        { -1.5m, -1m },
        { -2.5m, -2m },
    };

    public static TheoryData<decimal, decimal> JustBelowAHalf => new()
    {
        { 0.4999999999999999999999999999m, 0m },

        // The double just below a half, which Math.Floor(x + 0.5) takes to 1.
        { 0.49999999999999994m, 0m },

        // Adding a half here rounds away decimal's last digit and gives 8.
        { 7.4999999999999999999999999999m, 7m },
    };

    public static TheoryData<decimal, decimal> NoTie => new()
    {
        { 0m, 0m },
        { 5m, 5m },
        { 2.4m, 2m },
        { 2.6m, 3m },
        { -2.6m, -3m },

        // MidpointRounding.ToPositiveInfinity is a ceiling and would give 2.
        { 1.25m, 1m },
    };

    public static TheoryData<decimal, decimal> ThousandsUp => new()
    {
        { 0m, 0m },
        { 0.01m, 1000m },
        { 12m, 1000m },
        { 999.99m, 1000m },
        { 1000m, 1000m },
        { 1000.01m, 2000m },
        { 80_681.9m, 81_000m },
        { -1500m, -1000m },
    };

    [Theory]
    [MemberData(nameof(Ties))]
    public void Nearest_sends_a_tie_toward_positive_infinity(decimal value, decimal expected) =>
        Assert.Equal(expected, Rounding.Nearest(value));

    [Theory]
    [MemberData(nameof(JustBelowAHalf))]
    public void Nearest_rounds_a_value_just_below_a_half_down(decimal value, decimal expected) =>
        Assert.Equal(expected, Rounding.Nearest(value));

    [Theory]
    [MemberData(nameof(NoTie))]
    public void Nearest_takes_any_other_value_to_the_closer_whole_number(decimal value, decimal expected) =>
        Assert.Equal(expected, Rounding.Nearest(value));

    [Theory]
    [MemberData(nameof(ThousandsUp))]
    public void UpToThousand_rounds_toward_positive_infinity_to_a_multiple_of_a_thousand(
        decimal value,
        decimal expected) =>
        Assert.Equal(expected, Rounding.UpToThousand(value));
}
