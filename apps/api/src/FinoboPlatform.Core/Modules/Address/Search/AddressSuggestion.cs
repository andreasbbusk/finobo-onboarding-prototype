using System.Text.Json.Serialization;

namespace FinoboPlatform.Core.Modules.Address.Search;

/// <summary>One autocomplete match, as the caller sees it.</summary>
/// <param name="Id">The Raadtilbolig address slug. It is what <c>POST /address/enrich</c> takes.</param>
/// <param name="DisplayLabel">The whole address on one line, for the picker.</param>
public sealed record AddressSuggestion(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("displayLabel")] string DisplayLabel)
{
    // Address and City trim on set: the schema promises trimmed values, which response validation
    // cannot check.
    /// <summary>Street and house number.</summary>
    [JsonPropertyName("address")]
    public required string Address
    {
        get;
        init => field = value?.Trim()!;
    }

    /// <summary>Danish postcode.</summary>
    [JsonPropertyName("zipCode")]
    public required int ZipCode { get; init; }

    /// <summary>Town.</summary>
    [JsonPropertyName("city")]
    public required string City
    {
        get;
        init => field = value?.Trim()!;
    }
}
