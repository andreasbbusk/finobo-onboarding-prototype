using System.Text.Json.Serialization;
using FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>One property the provider names at an address, bound only for the type the miss log counts.</summary>
internal sealed record PropertyCandidateV3
{
    /// <summary>The provider's raw property type, narrowed by <see cref="PropertyTypes"/>.</summary>
    [JsonPropertyName("property_type")]
    public string? PropertyType { get; init; }
}
