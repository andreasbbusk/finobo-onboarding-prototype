using System.Text.Json.Serialization;
using FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>The provider's facts about one property.</summary>
internal sealed record HousingPropertyV3
{
    /// <summary>The address in display form, Danish characters included.</summary>
    // A null address or slug is provider drift (502); autocomplete drops a null-slug row because it has others.
    [JsonPropertyName("address")]
    [JsonConverter(typeof(NonNullStringConverter))]
    public required string Address { get; init; }

    /// <summary>The same address ASCII-folded — <c>ø</c> to <c>o</c>, <c>å</c> to <c>a</c>.</summary>
    [JsonPropertyName("address_slug")]
    [JsonConverter(typeof(NonNullStringConverter))]
    public required string AddressSlug { get; init; }

    /// <summary>The provider's numeric id, which becomes <c>bbrNumber</c>; null for a rental address.</summary>
    [JsonPropertyName("property_id")]
    public long? PropertyId { get; init; }

    /// <summary>The provider's raw property type, narrowed by <see cref="PropertyTypes"/>.</summary>
    [JsonPropertyName("property_type")]
    public string? PropertyType { get; init; }

    /// <summary>Weighted floor area in square metres.</summary>
    [JsonPropertyName("weighted_area")]
    public double? WeightedArea { get; init; }

    /// <summary>Postcode as text, which is what the provider sends.</summary>
    [JsonPropertyName("postal_code")]
    public string? PostalCode { get; init; }

    /// <summary>Town.</summary>
    [JsonPropertyName("city")]
    public string? City { get; init; }

    /// <summary>The public valuation — the third rung of the value ladder.</summary>
    [JsonPropertyName("latest_property_valuation")]
    public decimal? LatestPropertyValuation { get; init; }

    // Both years as floats: the provider sends the construction year as 1979.0, which an int binding refuses.
    /// <summary>The year of the public valuation.</summary>
    [JsonPropertyName("latest_valuation_year")]
    public double? LatestValuationYear { get; init; }

    /// <summary>The year the building was built.</summary>
    [JsonPropertyName("building_construction_year")]
    public double? BuildingConstructionYear { get; init; }

    /// <summary>When it was last bought, a local midnight with no offset.</summary>
    [JsonPropertyName("current_purchase_date")]
    public DateTime? CurrentPurchaseDate { get; init; }

    /// <summary>What it last changed hands for — the second rung.</summary>
    [JsonPropertyName("current_purchase_price")]
    public decimal? CurrentPurchasePrice { get; init; }

    /// <summary>How it last changed hands; free-form, either snake_case or a Danish label.</summary>
    [JsonPropertyName("current_transfer_type")]
    public string? CurrentTransferType { get; init; }

    /// <summary>The provider's own model estimate — the first rung.</summary>
    [JsonPropertyName("predicted_total_purchase_sum")]
    public decimal? PredictedTotalPurchaseSum { get; init; }
}
