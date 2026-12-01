using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.UnitTests.Support;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class DecimalPowerTests
{
    // Squaring and plain multiplication round decimal's 28th digit at different steps, about 1e-26
    // apart at 600, so 1e-24 tolerates that and still catches a wrong product.
    private const decimal Drift = 1e-24m;

    private const decimal FourPercentMonthly = 1m + (4m / 100m / 12m);

    private const decimal HundredPercentMonthly = 1m + (100m / 100m / 12m);

    public static TheoryData<decimal, int> Powers => new()
    {
        { 0m, 0 },
        { -2m, 0 },
        { FourPercentMonthly, 0 },
        { 0m, 1 },
        { -2m, 1 },
        { FourPercentMonthly, 1 },
        { -2m, 7 },
        { FourPercentMonthly, 600 },
        { 1m + (2.5m / 100m / 12m), 600 },
    };

    [Theory]
    [MemberData(nameof(Powers))]
    public void Agrees_with_repeated_multiplication(decimal value, int exponent) =>
        DecimalAssertions.RelativelyClose(RepeatedProduct(value, exponent), DecimalPower.Of(value, exponent), Drift);

    [Fact]
    public void A_hundred_percent_over_six_hundred_months_stays_inside_decimal() =>
        DecimalAssertions.RelativelyClose(
            RepeatedProduct(HundredPercentMonthly, 600),
            DecimalPower.Of(HundredPercentMonthly, 600),
            Drift);

    [Fact]
    public void A_negative_exponent_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DecimalPower.Of(2m, -1));

    private static decimal RepeatedProduct(decimal value, int exponent)
    {
        var product = 1m;

        for (var step = 0; step < exponent; step++)
        {
            product *= value;
        }

        return product;
    }
}
