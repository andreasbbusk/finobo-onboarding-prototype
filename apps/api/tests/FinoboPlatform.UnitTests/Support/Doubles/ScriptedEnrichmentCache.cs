using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>An enrichment cache a test scripts, and reads the writes back out of.</summary>
internal sealed class ScriptedEnrichmentCache : IEnrichmentCache
{
    private readonly List<StoredProperty> _stored = [];

    private readonly List<string> _read = [];

    /// <summary>What every lookup answers with.</summary>
    internal EnrichedProperty? Cached { get; set; }

    /// <summary>Everything the service wrote, in order.</summary>
    internal IReadOnlyList<StoredProperty> Stored => _stored;

    /// <summary>The keys the service looked up, in order.</summary>
    internal IReadOnlyList<string> Read => _read;

    /// <summary>Records the key and answers with <see cref="Cached"/>.</summary>
    public Task<EnrichedProperty?> FindAsync(string address, CancellationToken cancellationToken)
    {
        _read.Add(address);

        return Task.FromResult(Cached);
    }

    /// <summary>Keeps the write in <see cref="Stored"/> instead of storing it.</summary>
    public Task StoreAsync(
        string address,
        EnrichedProperty enriched,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        _stored.Add(new StoredProperty(address, enriched, expiresAt));

        return Task.CompletedTask;
    }

    /// <summary>One write, as the cache saw it.</summary>
    internal sealed record StoredProperty(string Address, EnrichedProperty Property, DateTimeOffset ExpiresAt);
}
