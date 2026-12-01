using FinoboPlatform.Calculator.Arithmetic;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class NonNegativeTests
{
    [Fact]
    public void A_positive_difference_is_kept_so_1000_less_400_is_600() =>
        Assert.Equal(600m, NonNegative.Difference(1_000m, 400m));

    [Fact]
    public void An_equal_amount_leaves_0() =>
        Assert.Equal(0m, NonNegative.Difference(1_000m, 1_000m));

    [Fact]
    public void A_negative_difference_stops_at_0() =>
        Assert.Equal(0m, NonNegative.Difference(400m, 1_000m));
}
