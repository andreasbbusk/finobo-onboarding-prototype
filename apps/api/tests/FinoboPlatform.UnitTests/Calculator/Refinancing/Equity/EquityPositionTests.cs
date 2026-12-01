using FinoboPlatform.Calculator.Refinancing.Equity;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Equity;

public sealed class EquityPositionTests
{
    [Fact]
    public void Frees_the_uplifted_value_less_the_new_debt_so_3_240_000_less_990_000_frees_2_250_000()
    {
        var equity = EquityPosition.Of(Property(3_000_000m, 3_240_000m), 990_000m, stayingSecuredDebt: 0m);

        Assert.Equal(2_250_000m, equity.FreeEquity);
    }

    [Fact]
    public void Frees_less_by_the_staying_debt_on_the_property_so_400_000_more_frees_1_850_000()
    {
        var equity = EquityPosition.Of(Property(3_000_000m, 3_240_000m), 990_000m, stayingSecuredDebt: 400_000m);

        Assert.Equal(1_850_000m, equity.FreeEquity);
    }

    [Fact]
    public void Measures_loan_to_value_over_the_uplifted_value_free_equity_uses_so_2_450_000_over_4_520_000_not_4_000_000()
    {
        var equity = EquityPosition.Of(Property(4_000_000m, 4_520_000m), 2_450_000m, stayingSecuredDebt: 0m);

        Assert.Equal((2_070_000m, 2_450_000m / 4_520_000m), (equity.FreeEquity, equity.LoanToValue));
    }

    // Above 1 stays as it is: a property that fell in value can owe more than it is worth.
    [Fact]
    public void A_debt_above_the_uplifted_value_frees_nothing_and_measures_above_1_so_1_000_000_on_972_000()
    {
        var equity = EquityPosition.Of(Property(900_000m, 972_000m), 1_000_000m, stayingSecuredDebt: 0m);

        Assert.Equal((0m, 1_000_000m / 972_000m), (equity.FreeEquity, equity.LoanToValue));
    }

    [Fact]
    public void Counts_the_staying_debt_on_the_property_in_loan_to_value_so_600_000_beside_500_000_on_880_000_is_1_25()
    {
        var equity = EquityPosition.Of(Property(800_000m, 880_000m), 600_000m, stayingSecuredDebt: 500_000m);

        Assert.Equal((0m, 1.25m), (equity.FreeEquity, equity.LoanToValue));
    }

    [Fact]
    public void Keeps_the_free_equity_unrounded_so_2_825_005_65_less_0_4_is_2_825_005_25()
    {
        var equity = EquityPosition.Of(Property(2_500_005m, 2_825_005.65m), 0.4m, stayingSecuredDebt: 0m);

        Assert.Equal(2_825_005.25m, equity.FreeEquity);
    }

    [Fact]
    public void Measures_no_loan_to_value_on_a_value_of_0()
    {
        var equity = EquityPosition.Of(Property(0m, 0m), 500_000m, stayingSecuredDebt: 0m);

        Assert.Equal((0m, 0m), (equity.FreeEquity, equity.LoanToValue));
    }

    private static PropertyPosition Property(decimal value, decimal upliftedValue) =>
        new(value, PropertyZone.Unknown, 8m, upliftedValue, LendingLimit: 0.8m * upliftedValue);
}
