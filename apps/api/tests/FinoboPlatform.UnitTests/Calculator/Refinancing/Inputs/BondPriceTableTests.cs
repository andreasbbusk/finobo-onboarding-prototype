using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Inputs;

// Table A is a realistic spread of prices, and each lookup below follows from it by hand.
public sealed class BondPriceTableTests
{
    private static readonly BondPricePoint[] TableA =
    [
        new(0.5m, 72.17m), new(1.0m, 78.75m), new(1.5m, 81.80m), new(2.0m, 86.55m),
        new(2.5m, 90.48m), new(3.0m, 94.45m), new(3.5m, 97.70m), new(4.0m, 100m),
    ];

    public static TheoryData<decimal> AnyRate => new() { 0m, 4m, 30m };

    public static TheoryData<decimal, decimal> PointsOutsideTheRange => new()
    {
        { 3m, 0m },
        { 3m, -0.01m },
        { -0.01m, 94m },
        { 100.01m, 94m },
    };

    public static TheoryData<decimal, decimal> PointsAtTheEnds => new()
    {
        { 3m, 0.01m },
        { 0m, 94m },
        { 100m, 94m },
    };

    [Theory]
    [MemberData(nameof(AnyRate))]
    public void An_empty_table_prices_every_rate_at_par_100(decimal ratePercent) =>
        Assert.Equal(100m, new BondPriceTable([]).PriceAt(ratePercent));

    [Fact]
    public void Reads_table_a_linearly_so_1_25_percent_lies_halfway_from_78_75_to_81_80_at_80_275() =>
        Assert.Equal(80.275m, new BondPriceTable(TableA).PriceAt(1.25m));

    [Fact]
    public void Reads_table_a_flat_beyond_its_ends_so_0_1_percent_is_72_17_and_5_percent_is_100()
    {
        var table = new BondPriceTable(TableA);

        Assert.Equal((72.17m, 100m), (table.PriceAt(0.1m), table.PriceAt(5m)));
    }

    [Theory]
    [MemberData(nameof(PointsOutsideTheRange))]
    public void Refuses_a_price_not_above_0_or_a_rate_outside_0_to_100(decimal ratePercent, decimal price) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "points",
            () => new BondPriceTable([new(1m, 80m), new(ratePercent, price)]));

    [Theory]
    [MemberData(nameof(PointsAtTheEnds))]
    public void Accepts_a_price_just_above_0_and_rates_of_0_and_100(decimal ratePercent, decimal price) =>
        Assert.Equal(price, new BondPriceTable([new(1m, 80m), new(ratePercent, price)]).PriceAt(ratePercent));

    // A point no constructor ran for, as a missing value can arrive from configuration.
    [Fact]
    public void Refuses_a_default_point_whose_price_is_0() =>
        Assert.Throws<ArgumentOutOfRangeException>("points", () => new BondPriceTable([default]));

    [Fact]
    public void Refuses_a_rate_listed_twice_even_apart()
    {
        BondPricePoint[] threeListedTwice = [new(3m, 94m), new(1m, 80m), new(3m, 95m)];

        Assert.Throws<ArgumentException>("points", () => new BondPriceTable(threeListedTwice));
    }

    [Fact]
    public void Accepts_the_same_prices_at_distinct_rates()
    {
        BondPricePoint[] distinctRates = [new(3m, 94m), new(1m, 80m), new(4m, 95m)];

        Assert.Equal(94m, new BondPriceTable(distinctRates).PriceAt(3m));
    }

    [Fact]
    public void Prices_a_principal_per_100_so_1_000_000_at_98_comes_to_980_000() =>
        Assert.Equal(980_000m, BondPriceTable.AmountAt(1_000_000m, 98m));

    [Fact]
    public void Keeps_the_points_in_the_order_they_were_listed()
    {
        BondPricePoint[] unsorted = [new(3m, 94.45m), new(1m, 78.75m), new(4m, 100m)];

        Assert.Equal(unsorted, new BondPriceTable(unsorted).Points);
    }
}
