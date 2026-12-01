using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinoboPlatform.Core.Modules.Address.Enrichment;

// Also the storage format of platform.property_enrichment_cache.property_data, so renaming a
// JSON name orphans every stored row.
/// <summary>A property as the enrichment provider describes it, plus its provenance blob.</summary>
public sealed record EnrichedProperty
{
    /// <summary>The <see cref="EnrichmentData"/> key of the provider's slug, which keys the enrichment cache.</summary>
    public const string EnrichmentDataSlugKey = "slug";

    /// <summary>The <see cref="EnrichmentData"/> key of the provider's raw property type, where this build knows it.</summary>
    public const string EnrichmentDataPropertyTypeKey = "propertyType";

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

    /// <summary>The provider's property type, already in Danish. Null when it had none.</summary>
    [JsonPropertyName("propertyType")]
    public required string? PropertyType { get; init; }

    /// <summary>Weighted floor area, rounded to whole square metres.</summary>
    [JsonPropertyName("squareMeters")]
    public required int? SquareMeters { get; init; }

    /// <summary>What the property is estimated to be worth, in kroner.</summary>
    [JsonPropertyName("estimatedValue")]
    public required decimal? EstimatedValue { get; init; }

    // WhenWritingNull: the contract has the signal, the source and enrichmentData as .optional(), not
    // .nullable(), so an explicit null fails the client's parse.
    /// <summary>Which <see cref="PropertyValueSignals"/> rung produced the estimate; null alongside a null estimate.</summary>
    [JsonPropertyName("estimatedValueSignal")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EstimatedValueSignal { get; init; }

    /// <summary>Which <see cref="PropertyValueSources"/> value produced the estimate. Never set here.</summary>
    [JsonPropertyName("estimatedValueSource")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EstimatedValueSource { get; init; }

    /// <summary>The provider's own id for the property.</summary>
    [JsonPropertyName("bbrNumber")]
    public required string? BbrNumber { get; init; }

    // A JsonElement dictionary for z.record(z.string(), z.unknown()): a typed component would make the
    // client reject a blob a later provider version widened.
    // The client echoes it, so only the slug is read out of a client's copy, as a cache key the client could send anyway.
    /// <summary>Opaque provenance, produced server-side and echoed back by the client.</summary>
    [JsonPropertyName("enrichmentData")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, JsonElement>? EnrichmentData { get; init; }

    // Server-only: the published shape copies named fields, and a client-sent property never carries it.
    /// <summary>The provider's facts behind the HubSpot upload; null on a property a client sent.</summary>
    [JsonPropertyName("facts")]
    public PropertyFacts? Facts { get; init; }

    // Required, so a row stored without loans fails to deserialize and is fetched again.
    /// <summary>The mortgages and bank loans registered against it; empty on a property a client sent.</summary>
    [JsonPropertyName("registeredLoans")]
    public required IReadOnlyList<RegisteredLoan> RegisteredLoans { get; init; }
}
