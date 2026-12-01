using FinoboPlatform.Calculator.Arithmetic;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class LoanToValueTests
{
    [Fact]
    public void A_debt_of_1_550_000_on_3_100_000_is_a_half() =>
        Assert.Equal(0.5m, LoanToValue.Of(1_550_000m, 3_100_000m));

    [Fact]
    public void No_debt_on_a_valued_property_is_zero() =>
        Assert.Equal(0m, LoanToValue.Of(0m, 3_100_000m));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_value_that_is_not_positive_has_no_loan_to_value(int value) =>
        Assert.Null(LoanToValue.Of(1_550_000m, value));

    [Fact]
    public void Only_the_value_is_guarded_so_a_negative_debt_gives_a_negative_fraction() =>
        Assert.Equal(-0.25m, LoanToValue.Of(-500_000m, 2_000_000m));
}
