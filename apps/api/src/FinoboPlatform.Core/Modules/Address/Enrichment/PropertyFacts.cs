using System.Text.Json.Serialization;

namespace FinoboPlatform.Core.Modules.Address.Enrichment;

/// <summary>What the provider knows about a property that the contract does not publish.</summary>
public sealed record PropertyFacts
{
    /// <summary>The latest public property valuation, in kroner.</summary>
    [JsonPropertyName("publicValuation")]
    public required decimal? PublicValuation { get; init; }

    /// <summary>The year of that valuation; the provider has no day.</summary>
    [JsonPropertyName("publicValuationYear")]
    public required int? PublicValuationYear { get; init; }

    /// <summary>The day it was last bought.</summary>
    [JsonPropertyName("lastPurchaseDate")]
    public required DateOnly? LastPurchaseDate { get; init; }

    /// <summary>The year its building was built.</summary>
    [JsonPropertyName("constructionYear")]
    public required int? ConstructionYear { get; init; }
}
