using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The markets and bond-price tables the refinancing tests build on.</summary>
internal static class TestMarkets
{
    /// <summary>The shipped lending limit: mortgage credit up to 80 % of the uplifted value.</summary>
    internal const decimal LendingLimitPercent = 80m;

    /// <summary>No listed prices, so every bond is priced at par.</summary>
    internal static BondPriceTable NoBondPrices { get; } = new([]);

    // Whole prices at whole rates, so every conversion read from the table can be checked by hand.
    /// <summary>The five-point table: 80 at 1 % rising to 102 at 5 %.</summary>
    internal static BondPriceTable FivePointBondPrices { get; } =
        new([new(1m, 80m), new(2m, 88m), new(3m, 94m), new(4m, 99m), new(5m, 102m)]);

    /// <summary>A priced market: a 3.5 % benchmark and the five-point table.</summary>
    internal static MarketAssumptions FivePointMarket { get; } = At(3.5m, FivePointBondPrices);

    /// <summary>A configured market at the benchmark rate with every bond at par.</summary>
    internal static MarketAssumptions At(decimal benchmarkRatePercent) => At(benchmarkRatePercent, NoBondPrices);

    /// <summary>A configured market at the benchmark rate with the given bond prices.</summary>
    internal static MarketAssumptions At(decimal benchmarkRatePercent, BondPriceTable bondPrices) =>
        new(benchmarkRatePercent, LendingLimitPercent, bondPrices, MarketSource.Configured);
}
