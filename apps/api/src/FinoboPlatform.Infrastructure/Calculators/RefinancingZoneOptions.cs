namespace FinoboPlatform.Infrastructure.Calculators;

/// <summary>How far each zone raises a value the customer entered, and the major-city postcodes.</summary>
public sealed class RefinancingZoneOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Calculators:Refinancing:Zones";

    /// <summary>The uplift in the major-city zone, in percent.</summary>
    public decimal? MajorCityUpliftPercent { get; set; }

    /// <summary>The uplift off the major-city list, in percent.</summary>
    public decimal? UnknownUpliftPercent { get; set; }

    // One string, so one environment variable replaces the whole list; a bound list could only be added to.
    /// <summary>The major-city postcodes as comma-separated ranges or single postcodes, such as <c>1000-2999,5000</c>.</summary>
    public string? MajorCityPostcodes { get; set; }
}
