using FinoboPlatform.Core.Modules.Address.Provider;

namespace FinoboPlatform.Core.Modules.Address.Enrichment;

/// <summary>What enrich answers: the provider's property, or the picked address alone and why.</summary>
/// <param name="Property">The provider's property, cached or fresh, or the picked address alone.</param>
public sealed record PropertyEnrichment(EnrichedProperty Property)
{
    /// <summary>Whether the picked address stands in for a provider failure.</summary>
    public bool ProviderFailed { get; init; }

    /// <summary>The provider's miss the picked address stands in for.</summary>
    public AddressProviderMiss? Miss { get; init; }
}
