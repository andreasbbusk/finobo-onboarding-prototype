using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using CoreEnrichment = FinoboPlatform.Core.Modules.Address.Enrichment;
using CoreSearch = FinoboPlatform.Core.Modules.Address.Search;

namespace FinoboPlatform.Api.Modules.Address.Responses;

/// <summary>One autocomplete match.</summary>
public sealed record AddressSuggestion
{
    /// <summary>The provider's address slug. This is what <c>POST /address/enrich</c> takes.</summary>
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>The whole address on one line, ready to show in a picker.</summary>
    [JsonPropertyName("displayLabel")]
    public required string DisplayLabel { get; init; }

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

    /// <summary>The published shape of a core search suggestion.</summary>
    internal static AddressSuggestion From(CoreSearch.AddressSuggestion suggestion)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        return new AddressSuggestion
        {
            Id = suggestion.Id,
            DisplayLabel = suggestion.DisplayLabel,
            Address = suggestion.Address,
            ZipCode = suggestion.ZipCode,
            City = suggestion.City,
        };
    }
}
