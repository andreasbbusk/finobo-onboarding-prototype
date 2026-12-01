using FinoboPlatform.Calculator.Arithmetic;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class PercentTests
{
    [Fact]
    public void Four_percent_as_a_fraction_is_four_hundredths() =>
        Assert.Equal(0.04m, Percent.AsFraction(4m));

    [Fact]
    public void A_whole_as_a_fraction_is_one() =>
        Assert.Equal(1m, Percent.AsFraction(Percent.Whole));

    [Fact]
    public void Four_percent_of_250_is_10() =>
        Assert.Equal(10m, Percent.Of(250m, 4m));

    [Fact]
    public void Of_multiplies_first_so_a_percent_too_small_to_divide_first_still_counts() =>
        Assert.Equal(0.00000000000000000000000001m, Percent.Of(1_000m, 0.000000000000000000000000001m));
}
