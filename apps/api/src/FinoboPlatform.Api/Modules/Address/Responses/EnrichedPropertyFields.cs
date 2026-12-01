using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Contracts;
using CoreEnrichment = FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Api.Modules.Address.Responses;

// estimatedValueSignal and enrichmentData stay on each subtype: the response needs [JsonIgnore]
// on them, and the validation generator never validates a [JsonIgnore] member. A subtype's
// members carry [JsonPropertyOrder(1)] because the serializer writes them before these otherwise.

/// <summary>The fields an enriched property carries out of the enrich endpoint and back into registration.</summary>
public abstract class EnrichedPropertyFields
{
    // [MaxLength] and not [StringLength]: the latter also publishes a minLength of 0,
    // which the contract does not have.
    /// <summary>Street and house number, trimmed, at most 255 characters.</summary>
    [JsonPropertyName("address")]
    [MaxLength(CoreEnrichment.EnrichedPropertyRules.AddressMaxLength)]
    public required string Address { get; init; }

    /// <summary>Danish postcode, 1000 to 9999.</summary>
    [JsonPropertyName("zipCode")]
    [Range(
        CoreEnrichment.EnrichedPropertyRules.ZipCodeMinimum,
        CoreEnrichment.EnrichedPropertyRules.ZipCodeMaximum)]
    public required int ZipCode { get; init; }

    /// <summary>Town, trimmed, at most 120 characters.</summary>
    [JsonPropertyName("city")]
    [MaxLength(CoreEnrichment.EnrichedPropertyRules.CityMaxLength)]
    public required string City { get; init; }

    /// <summary>The property type as a Danish label, or null where the provider gave none.</summary>
    [JsonPropertyName("propertyType")]
    public required string? PropertyType { get; init; }

    /// <summary>Weighted floor area in whole square metres, 0 to 9999, or null where unknown.</summary>
    [JsonPropertyName("squareMeters")]
    [Range(
        CoreEnrichment.EnrichedPropertyRules.SquareMetersMinimum,
        CoreEnrichment.EnrichedPropertyRules.SquareMetersMaximum)]
    public required int? SquareMeters { get; init; }

    // Limited as propertyValue, which a client sends it back as.
    /// <summary>What the property is estimated to be worth, in kroner, or null where unknown.</summary>
    [JsonPropertyName("estimatedValue")]
    [MaxDecimals(DanishKroner.Decimals)]
    public required decimal? EstimatedValue { get; init; }

    /// <summary>The provider's own id for the property, or null where it has none.</summary>
    [JsonPropertyName("bbrNumber")]
    public required string? BbrNumber { get; init; }
}
