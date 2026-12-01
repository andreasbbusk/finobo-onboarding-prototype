using FinoboPlatform.Calculator.Arithmetic;

namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>How far each zone raises a value the customer entered, and the major-city postcodes.</summary>
/// <exception cref="ArgumentOutOfRangeException">
/// An uplift lies outside 0 to 100 percent, or a postcode range lies outside 1000 to 9999 or ends before it starts.
/// </exception>
public sealed record ZoneUplifts(
    decimal MajorCityUpliftPercent,
    decimal UnknownUpliftPercent,
    IReadOnlyList<PostcodeRange> MajorCityPostcodes)
{
    /// <summary>The uplift in the major-city zone, in percent.</summary>
    public decimal MajorCityUpliftPercent { get; } = InputRange.Percentage(MajorCityUpliftPercent);

    /// <summary>The uplift off the major-city list, in percent.</summary>
    public decimal UnknownUpliftPercent { get; } = InputRange.Percentage(UnknownUpliftPercent);

    /// <summary>The postcode ranges of the major-city zone, as listed.</summary>
    public IReadOnlyList<PostcodeRange> MajorCityPostcodes { get; } = CheckedRanges(MajorCityPostcodes);

    /// <summary>The zone the property lies in.</summary>
    public PropertyZone ZoneOf(PropertyInput property)
    {
        ArgumentNullException.ThrowIfNull(property);

        if (MajorCityPostcodes.Any(range => range.Contains(property.Postcode)))
        {
            return PropertyZone.MajorCity;
        }

        return PropertyZone.Unknown;
    }

    /// <summary>The value after its zone's uplift, which only a value the customer entered takes; unrounded.</summary>
    public decimal UpliftedValue(PropertyInput property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return property.Value * (1m + Percent.AsFraction(UpliftPercent(property)));
    }

    /// <summary>The uplift the value takes, in percent: its zone's if the customer entered it, else 0.</summary>
    public decimal UpliftPercent(PropertyInput property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return TakesUplift(property.ValueSource) ? UpliftPercent(ZoneOf(property)) : 0m;
    }

    // No discard arm, so a new zone fails the build here until it has an uplift of its own.
    /// <summary>The uplift the zone gives a value the customer entered, in percent.</summary>
    public decimal UpliftPercent(PropertyZone zone) =>
        zone switch
        {
            PropertyZone.MajorCity => MajorCityUpliftPercent,
            PropertyZone.Unknown => UnknownUpliftPercent,
        };

    // Only the customer's own estimate is raised; the provider's model estimate, sale price and public valuation
    // are used as they come. No discard arm, so a new source fails the build here until someone decides.
    private static bool TakesUplift(ValueSource source) =>
        source switch
        {
            ValueSource.Avm => false,
            ValueSource.LastSale => false,
            ValueSource.PublicValuation => false,
            ValueSource.UserInput => true,
        };

    // Checked here, not on the range: a default range never runs a constructor.
    private static IReadOnlyList<PostcodeRange> CheckedRanges(IReadOnlyList<PostcodeRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges, nameof(MajorCityPostcodes));

        foreach (var range in ranges)
        {
            _ = InputRange.Postcode(range.First, nameof(MajorCityPostcodes));
            _ = InputRange.Postcode(range.Last, nameof(MajorCityPostcodes));
            ArgumentOutOfRangeException.ThrowIfLessThan(range.Last, range.First, nameof(MajorCityPostcodes));
        }

        return [.. ranges];
    }
}
