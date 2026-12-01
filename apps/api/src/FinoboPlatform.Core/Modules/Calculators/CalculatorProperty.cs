using FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>The property a calculator run is made over, as far as the caller knows it.</summary>
/// <param name="Valuation">Its value and that value's source, or null where no value is known.</param>
/// <param name="Postcode">Its Danish postcode, or null where none is known.</param>
public sealed record CalculatorProperty(CalculatorValuation? Valuation, int? Postcode)
{
    /// <summary>A submitted property, valued only where its estimate says where it came from.</summary>
    public static CalculatorProperty Of(EnrichedProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);

        var valuation = property.EstimatedValue is { } value && ValueSources.Of(property) is { } source
            ? new CalculatorValuation(value, source)
            : null;

        return new CalculatorProperty(valuation, property.ZipCode);
    }
}
