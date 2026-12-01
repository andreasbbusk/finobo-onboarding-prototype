using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>An enrichment cache a test scripts, and reads the writes back out of.</summary>
internal sealed class ScriptedEnrichmentCache : IEnrichmentCache
{
    private readonly List<EnrichedProperty> _stored = [];

    /// <summary>What every lookup answers with.</summary>
    internal EnrichedProperty? Cached { get; set; }

    /// <summary>Everything the endpoint wrote, in order.</summary>
    internal IReadOnlyList<EnrichedProperty> Stored => _stored;

    public Task<EnrichedProperty?> FindAsync(string address, CancellationToken cancellationToken) =>
        Task.FromResult(Cached);

    public Task StoreAsync(
        string address,
        EnrichedProperty enriched,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        _stored.Add(enriched);

        return Task.CompletedTask;
    }
}
