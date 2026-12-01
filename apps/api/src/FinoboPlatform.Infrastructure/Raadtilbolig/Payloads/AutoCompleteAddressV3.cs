using System.Text.Json.Serialization;

// The provider's shapes, modelled only where its schema marks a field required or the mapper reads
// it. The `required` modifiers are load-bearing: a payload missing one is the unexpected_shape
// failure. Full shape: https://api.raadtilbolig.dk/v3/openapi.json.
namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>The address half of one autocomplete row.</summary>
internal sealed record AutoCompleteAddressV3
{
    /// <summary>The slug that identifies the property. It becomes the suggestion's id.</summary>
    [JsonPropertyName("slug")]
    public required string Slug { get; init; }
}
