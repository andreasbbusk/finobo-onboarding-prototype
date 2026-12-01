using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Address.Requests;

// Public: AddValidation's source generator silently skips internal types (RequestDtoContractTests).

/// <summary>The address to enrich, identified by the slug a search suggestion carried.</summary>
public sealed class EnrichAddressRequest
{
    /// <summary>
    /// The provider's slug, from the <c>id</c> of a <c>GET /address/search</c> suggestion.
    /// Whitespace only is rejected with <c>slug is required</c>.
    /// </summary>
    [JsonPropertyName("slug")]
    // AllowEmptyStrings plus MinLength(1): [Required] trims first, so a blank slug would be refused
    // before the service answers `slug is required`.
    [Required(AllowEmptyStrings = true)]
    [MinLength(1)]
    public required string Slug { get; set; }

    /// <summary>
    /// What the picker showed. Read only when the provider has no answer, as the address to fall back on
    /// before the slug. May be omitted.
    /// </summary>
    [JsonPropertyName("displayLabel")]
    public string DisplayLabel { get; set; } = null!;
}
