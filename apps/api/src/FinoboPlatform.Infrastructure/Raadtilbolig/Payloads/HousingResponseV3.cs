using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>The property answer: the facts, and the land-registry records the address links to.</summary>
internal sealed record HousingResponseV3
{
    /// <summary>The link status on which the registry records are the property's own.</summary>
    internal const string Matched = "matched";

    /// <summary>The link status on which the provider names properties at the address but ties it to none.</summary>
    internal const string Unresolved = "unresolved";

    /// <summary>How the address links to the registry: <c>matched</c>, <c>unresolved</c> or <c>not_found</c>.</summary>
    [JsonPropertyName("address_link_status")]
    [JsonConverter(typeof(NonNullStringConverter))]
    public required string AddressLinkStatus { get; init; }

    /// <summary>The facts, or null where the provider has no single property for the address.</summary>
    [JsonPropertyName("property")]
    public HousingPropertyV3? Property { get; init; }

    // Read for logging only: a candidate may be the whole building or another unit, not the customer's home.
    /// <summary>The properties the provider names at the address, the resolved one among them.</summary>
    [JsonPropertyName("property_candidates")]
    public IReadOnlyList<PropertyCandidateV3>? PropertyCandidates { get; init; }

    /// <summary>The registry records the address links to, each with its loans.</summary>
    [JsonPropertyName("registry_objects")]
    public IReadOnlyList<RegistryObject>? RegistryObjects { get; init; }

    /// <summary>Set where the provider says data is missing, as when Tinglysning is down; absent otherwise.</summary>
    [JsonPropertyName("error")]
    public HousingDataError? Error { get; init; }
}
