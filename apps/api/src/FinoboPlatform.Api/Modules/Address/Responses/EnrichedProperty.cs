using System.Text.Json;
using System.Text.Json.Serialization;
using CoreEnrichment = FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Api.Modules.Address.Responses;

/// <summary>A property, enriched. Member order is the serialization order.</summary>
public sealed class EnrichedProperty : EnrichedPropertyFields
{
    /// <summary>
    /// Where the provider's <c>estimatedValue</c> came from, <c>avm</c>, <c>last_sale</c> or
    /// <c>public_valuation</c>, and absent where there is no estimate.
    /// </summary>
    [JsonPropertyName("estimatedValueSignal")]
    [JsonPropertyOrder(1)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [OpenApi.Document.OptionalAllowedValues(
        CoreEnrichment.PropertyValueSignals.Avm,
        CoreEnrichment.PropertyValueSignals.LastSale,
        CoreEnrichment.PropertyValueSignals.PublicValuation)]
    public string EstimatedValueSignal { get; init; } = null!;

    /// <summary>
    /// Opaque provenance produced by this API and echoed back unchanged into registration.
    /// Nothing in it is a contract; capped at 32 768 serialized characters.
    /// </summary>
    [JsonPropertyName("enrichmentData")]
    [JsonPropertyOrder(1)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, JsonElement> EnrichmentData { get; init; } = null!;

    /// <summary>The published shape of a core enriched property.</summary>
    internal static EnrichedProperty From(CoreEnrichment.EnrichedProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return new EnrichedProperty
        {
            Address = property.Address,
            ZipCode = property.ZipCode,
            City = property.City,
            PropertyType = property.PropertyType,
            SquareMeters = property.SquareMeters,
            EstimatedValue = property.EstimatedValue,
            EstimatedValueSignal = property.EstimatedValueSignal!,
            BbrNumber = property.BbrNumber,
            EnrichmentData = property.EnrichmentData!,
        };
    }
}
