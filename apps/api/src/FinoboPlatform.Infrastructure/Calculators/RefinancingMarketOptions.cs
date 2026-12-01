using FinoboPlatform.Core;

namespace FinoboPlatform.Infrastructure.Calculators;

/// <summary>The market a refinancing calculation assumes, and whether it asks Raadtilbolig for live rates first.</summary>
public sealed class RefinancingMarketOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Calculators:Refinancing";

    /// <summary>The yearly rate in percent of the variable, interest-only loan the high-risk option moves loans into.</summary>
    public decimal? BenchmarkRatePercent { get; set; }

    /// <summary>Whether Raadtilbolig's live rate replaces the one above, which then becomes the fallback.</summary>
    public bool? UseRaadtilboligRates { get; set; }

    /// <summary>How long a calculation waits for the live rate quote before the configured rate applies.</summary>
    public TimeSpan RaadtilboligRatesTimeout { get; set; } = Timeouts.RaadtilboligRates;

    /// <summary>The most mortgage credit lends on a property, in percent of its uplifted value; above 0, at most 100.</summary>
    public decimal? LendingLimitPercent { get; set; }

    // Keyed by each entry's own configuration key, which the binder keeps where a list would renumber past a gap.
    /// <summary>Bond prices by coupon rate, one price per rate; with none, every bond is priced at par.</summary>
    public IDictionary<string, BondPriceSetting> BondPrices { get; } = new Dictionary<string, BondPriceSetting>();
}
