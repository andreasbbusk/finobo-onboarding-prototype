using System.Globalization;
using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Infrastructure.Calculators;

/// <summary>The zone uplifts as configured under <c>Calculators:Refinancing:Zones</c>.</summary>
public static class ConfiguredZoneUplifts
{
    private const string Section = RefinancingZoneOptions.SectionName;

    private const char EntrySeparator = ',';

    private const char RangeSeparator = '-';

    /// <summary>The configured zones, checked so that a missing or invalid setting stops the host from starting.</summary>
    /// <exception cref="InvalidOperationException">A setting is missing, unreadable or out of range.</exception>
    public static ZoneUplifts From(RefinancingZoneOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var majorCityPostcodes = MajorCityPostcodes(options.MajorCityPostcodes);

        try
        {
            return new ZoneUplifts(
                RequiredSetting.Of(options.MajorCityUpliftPercent, Section, nameof(RefinancingZoneOptions.MajorCityUpliftPercent)),
                RequiredSetting.Of(options.UnknownUpliftPercent, Section, nameof(RefinancingZoneOptions.UnknownUpliftPercent)),
                majorCityPostcodes);
        }
        catch (ArgumentOutOfRangeException refusal)
        {
            // The engine names what it refuses after its parameter, which is also the setting's name.
            throw SettingRefusal.Of(Section, $"{refusal.ParamName} is refused", refusal);
        }
    }

    // A list with no postcode in it would switch the major-city zone off without a word, so it counts as not set.
    private static PostcodeRange[] MajorCityPostcodes(string? list)
    {
        var ranges = Ranges(RequiredSetting.Of(list, Section, nameof(RefinancingZoneOptions.MajorCityPostcodes)));

        return ranges.Length > 0
            ? ranges
            : throw RequiredSetting.NotSet(Section, nameof(RefinancingZoneOptions.MajorCityPostcodes));
    }

    private static PostcodeRange[] Ranges(string list) =>
    [
        .. list.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Range),
    ];

    private static PostcodeRange Range(string entry) =>
        entry.Split(RangeSeparator, StringSplitOptions.TrimEntries) switch
        {
            [var single] when Postcode(single) is { } postcode => new PostcodeRange(postcode, postcode),
            [var first, var last] when Postcode(first) is { } firstPostcode && Postcode(last) is { } lastPostcode =>
                new PostcodeRange(firstPostcode, lastPostcode),
            _ => throw SettingRefusal.Of(
                RefinancingZoneOptions.SectionName,
                $"{nameof(RefinancingZoneOptions.MajorCityPostcodes)} lists '{entry}', which is neither a postcode nor a"
                + " range such as 1000-2999"),
        };

    private static int? Postcode(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var postcode) ? postcode : null;
}
