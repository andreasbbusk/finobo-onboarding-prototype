using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Calculator.Refinancing.Equity;

/// <summary>What the property is worth to the calculation, and the most mortgage credit lends on it.</summary>
/// <param name="Value">The value before any uplift, in kroner.</param>
/// <param name="Zone">The zone the property lies in, whether or not its value took the zone's uplift.</param>
/// <param name="UpliftPercent">The uplift given, in percent; 0 unless the customer entered the value.</param>
/// <param name="UpliftedValue">The value after the uplift, unrounded.</param>
/// <param name="LendingLimit">The most the new loan and the mortgages that stay may owe together, unrounded.</param>
public sealed record PropertyPosition(
    decimal Value,
    PropertyZone Zone,
    decimal UpliftPercent,
    decimal UpliftedValue,
    decimal LendingLimit)
{
    /// <summary>The property as the zones value it and the market lends on it.</summary>
    public static PropertyPosition Of(PropertyInput property, ZoneUplifts zones, MarketAssumptions market)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(zones);
        ArgumentNullException.ThrowIfNull(market);

        var upliftedValue = zones.UpliftedValue(property);

        return new PropertyPosition(
            property.Value,
            zones.ZoneOf(property),
            zones.UpliftPercent(property),
            upliftedValue,
            market.LendingLimitOn(upliftedValue));
    }
}
