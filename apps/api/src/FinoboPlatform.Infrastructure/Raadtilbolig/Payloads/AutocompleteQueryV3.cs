using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>One autocomplete row.</summary>
internal sealed record AutocompleteQueryV3
{
    /// <summary>
    /// The display-quality address the provider echoes back. Danish characters survive
    /// here and not in the slug, which is why the mapper prefers it.
    /// </summary>
    [JsonPropertyName("query")]
    public required string Query { get; init; }

    /// <summary>The match; null or absent where the provider matched nothing.</summary>
    [JsonPropertyName("address")]
    public AutoCompleteAddressV3? Address { get; init; }
}
