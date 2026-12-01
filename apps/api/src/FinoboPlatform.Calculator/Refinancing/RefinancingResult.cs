using FinoboPlatform.Calculator.Refinancing.Conversion;
using FinoboPlatform.Calculator.Refinancing.Current;
using FinoboPlatform.Calculator.Refinancing.Equity;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;

namespace FinoboPlatform.Calculator.Refinancing;

/// <summary>Everything a refinancing calculation worked out, in exact decimals.</summary>
/// <param name="Market">The market the calculation assumed.</param>
/// <param name="Zones">The zone uplifts the calculation assumed.</param>
/// <param name="Property">The property's value, uplift and lending limit, which every profile shares.</param>
/// <param name="Profiles">One outcome per new-loan profile, each with its own plan, in <see cref="RiskProfile"/> order.</param>
/// <param name="Sections">What the added modules contributed; empty when none was added.</param>
public sealed record RefinancingResult(
    RefinancingComposition Composition,
    MarketAssumptions Market,
    ZoneUplifts Zones,
    CurrentPosition Current,
    DebtConversionOutcome Conversion,
    PropertyPosition Property,
    IReadOnlyList<ProfileOutcome> Profiles,
    IReadOnlyList<RefinancingSection> Sections)
{
    /// <summary>The outcome of the profile with the given risk.</summary>
    /// <exception cref="InvalidOperationException">No profile, or more than one, has that risk.</exception>
    public ProfileOutcome Profile(RiskProfile risk) => Profiles.Single(profile => profile.Risk == risk);
}
