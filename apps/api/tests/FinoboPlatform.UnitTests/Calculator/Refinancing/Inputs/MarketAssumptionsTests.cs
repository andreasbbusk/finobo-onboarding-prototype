using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Inputs;

public sealed class MarketAssumptionsTests
{
    private const decimal Limit = 80m;

    private static readonly BondPriceTable NoPrices = new([]);

    public static TheoryData<decimal> RatesOutsideTheRange => new() { -0.01m, 100.01m };

    public static TheoryData<decimal> RatesAtTheEnds => new() { 0m, 100m };

    public static TheoryData<decimal> LimitsOutsideTheRange => new() { -0.01m, 0m, 100.01m };

    [Theory]
    [MemberData(nameof(RatesOutsideTheRange))]
    public void A_benchmark_rate_outside_0_to_100_percent_is_refused(decimal ratePercent) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "BenchmarkRatePercent",
            () => new MarketAssumptions(ratePercent, Limit, NoPrices, MarketSource.Configured));

    [Theory]
    [MemberData(nameof(RatesAtTheEnds))]
    public void Rates_of_0_or_100_percent_are_kept(decimal ratePercent)
    {
        var market = new MarketAssumptions(ratePercent, Limit, NoPrices, MarketSource.Raadtilbolig);

        Assert.Equal(ratePercent, market.BenchmarkRatePercent);
    }

    // A limit of 0 would let nothing move and show every saving as 0, so it is refused like a typo.
    [Theory]
    [MemberData(nameof(LimitsOutsideTheRange))]
    public void A_lending_limit_of_0_or_less_or_above_100_percent_is_refused(decimal limitPercent) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "LendingLimitPercent",
            () => new MarketAssumptions(4m, limitPercent, NoPrices, MarketSource.Configured));

    [Fact]
    public void Lends_its_limit_of_an_uplifted_value_so_80_percent_of_3_000_000_is_2_400_000_and_100_percent_all_of_it()
    {
        Assert.Equal(2_400_000m, new MarketAssumptions(4m, 80m, NoPrices, MarketSource.Configured).LendingLimitOn(3_000_000m));
        Assert.Equal(3_000_000m, new MarketAssumptions(4m, 100m, NoPrices, MarketSource.Configured).LendingLimitOn(3_000_000m));
    }

    [Fact]
    public void An_undefined_source_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "Source",
            () => new MarketAssumptions(4m, Limit, NoPrices, (MarketSource)7));

    [Fact]
    public void Keeps_the_source_as_given() =>
        Assert.Equal(
            MarketSource.Raadtilbolig,
            new MarketAssumptions(4m, Limit, NoPrices, MarketSource.Raadtilbolig).Source);

    [Fact]
    public void Keeps_the_quoted_loan_as_given_and_has_none_unless_given()
    {
        var benchmark = new QuotedLoan("Realkredit Danmark", "FKort");

        var quoted = new MarketAssumptions(3.11m, Limit, NoPrices, MarketSource.Raadtilbolig, benchmark);
        var configured = new MarketAssumptions(4m, Limit, NoPrices, MarketSource.Configured);

        Assert.Equal(benchmark, quoted.BenchmarkQuote);
        Assert.Null(configured.BenchmarkQuote);
    }

    [Fact]
    public void A_missing_bond_price_table_is_refused() =>
        Assert.Throws<ArgumentNullException>(
            "BondPriceTable",
            () => new MarketAssumptions(4m, Limit, null!, MarketSource.Configured));
}
