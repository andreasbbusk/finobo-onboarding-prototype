using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Api.Modules.Calculators.Requests;

/// <summary>A whole case to calculate: what the property is worth, where it is, and the loans on it.</summary>
public sealed class RefinancingCalculatorRequest : RefinancingCalculatorFields
{
    /// <summary>The property's Danish postcode, 1000 to 9999.</summary>
    [JsonPropertyName("zipCode")]
    [Range(EnrichedPropertyRules.ZipCodeMinimum, EnrichedPropertyRules.ZipCodeMaximum)]
    public required int ZipCode { get; set; }

    /// <inheritdoc/>
    protected override int CalculationZipCode => ZipCode;
}
