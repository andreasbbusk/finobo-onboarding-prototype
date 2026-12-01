using System.Text.Json.Serialization;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

/// <summary>One land-registry record the address links to, with the loans registered on it.</summary>
internal sealed record RegistryObject
{
    /// <summary>The kind of record that is the property itself, rather than a share of it or its building.</summary>
    internal const string PropertyKind = "property";

    /// <summary>One of <c>property</c>, <c>ideal_share</c>, <c>cooperative</c> or <c>main_property</c>.</summary>
    [JsonPropertyName("registry_kind")]
    public string? RegistryKind { get; init; }

    /// <summary>Every loan registered on the record, old liens included.</summary>
    [JsonPropertyName("loans")]
    public IReadOnlyList<HousingLoan>? Loans { get; init; }
}
