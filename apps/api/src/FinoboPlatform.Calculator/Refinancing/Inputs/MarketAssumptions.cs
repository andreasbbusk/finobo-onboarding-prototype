using FinoboPlatform.Calculator.Arithmetic;

namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>The rate, lending limit and bond prices a calculation assumes the market offers.</summary>
/// <exception cref="ArgumentOutOfRangeException">
/// The rate lies outside 0 to 100 percent, the lending limit is not above 0 or is above 100 percent, or the source
/// names no member.
/// </exception>
public sealed record MarketAssumptions(
    decimal BenchmarkRatePercent,
    decimal LendingLimitPercent,
    BondPriceTable BondPriceTable,
    MarketSource Source,
    QuotedLoan? BenchmarkQuote = null)
{
    /// <summary>The yearly rate in percent of the variable, interest-only loan the high-risk option moves loans into.</summary>
    public decimal BenchmarkRatePercent { get; } = InputRange.Percentage(BenchmarkRatePercent);

    /// <summary>The most mortgage credit lends on a property, in percent of its uplifted value, so 80 means 80 %.</summary>
    public decimal LendingLimitPercent { get; } = InputRange.PositivePercentage(LendingLimitPercent);

    /// <summary>The bond price at each coupon rate.</summary>
    public BondPriceTable BondPriceTable { get; } =
        BondPriceTable ?? throw new ArgumentNullException(nameof(BondPriceTable));

    /// <summary>Where the rate came from.</summary>
    public MarketSource Source { get; } = DefinedValue.Checked(Source);

    /// <summary>The loan the benchmark rate was quoted for; null when the rate was configured.</summary>
    public QuotedLoan? BenchmarkQuote { get; } = BenchmarkQuote;

    /// <summary>The most mortgage credit lends on a property of this uplifted value, in kroner.</summary>
    public decimal LendingLimitOn(decimal upliftedValue) => Percent.Of(upliftedValue, LendingLimitPercent);
}
