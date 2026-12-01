using System.Text.Json.Serialization;
using CoreSearch = FinoboPlatform.Core.Modules.Address.Search;

namespace FinoboPlatform.Api.Modules.Address.Responses;

/// <summary>The answer to <c>GET /address/search</c>.</summary>
public sealed record SearchAddressResponse
{
    /// <summary>The matches, best first, as the provider ordered them. May be empty.</summary>
    [JsonPropertyName("suggestions")]
    public required IReadOnlyList<AddressSuggestion> Suggestions { get; init; }

    /// <summary>The published shape of a core suggestion list.</summary>
    internal static SearchAddressResponse From(IEnumerable<CoreSearch.AddressSuggestion> suggestions) =>
        new() { Suggestions = [.. suggestions.Select(AddressSuggestion.From)] };
}
