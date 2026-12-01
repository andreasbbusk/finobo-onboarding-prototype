using FinoboPlatform.Calculator.Arithmetic;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

public sealed class WeightedMeanTests
{
    [Fact]
    public void Weights_each_rate_by_its_debt_so_12_555_000_over_2_450_000()
    {
        (decimal Rate, decimal Debt)[] loans = [(5m, 1_800_000m), (4.2m, 400_000m), (7.5m, 250_000m)];

        Assert.Equal(12_555_000m / 2_450_000m, WeightedMean.Of(loans, loan => loan.Rate, loan => loan.Debt));
    }

    [Fact]
    public void A_zero_weight_leaves_the_mean_where_it_was()
    {
        (decimal Rate, decimal Debt)[] loans = [(5m, 100_000m), (9m, 0m)];

        Assert.Equal(5m, WeightedMean.Of(loans, loan => loan.Rate, loan => loan.Debt));
    }

    [Fact]
    public void Nothing_to_weigh_has_no_mean() =>
        Assert.Null(WeightedMean.Of(Array.Empty<(decimal Rate, decimal Debt)>(), loan => loan.Rate, loan => loan.Debt));

    [Fact]
    public void Only_zero_weights_have_no_mean()
    {
        (decimal Rate, decimal Debt)[] loans = [(5m, 0m), (4m, 0m)];

        Assert.Null(WeightedMean.Of(loans, loan => loan.Rate, loan => loan.Debt));
    }

    [Fact]
    public void Weights_summing_below_zero_have_no_mean()
    {
        (decimal Rate, decimal Debt)[] loans = [(5m, 100_000m), (4m, -300_000m)];

        Assert.Null(WeightedMean.Of(loans, loan => loan.Rate, loan => loan.Debt));
    }
}
