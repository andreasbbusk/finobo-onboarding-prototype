using FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Core.Modules.Address.Interfaces;

/// <summary>
/// The stored enrichment results, keyed by address slug. Neither method throws: the cache sits in
/// front of the provider, not in place of it, so a failed call still answers from the provider.
/// </summary>
public interface IEnrichmentCache
{
    /// <summary>The stored property for <paramref name="address"/>, if one is good.</summary>
    /// <returns><see langword="null"/> for a miss, an expired or stale row, and a failed lookup alike.</returns>
    Task<EnrichedProperty?> FindAsync(string address, CancellationToken cancellationToken);

    /// <summary>
    /// Stores <paramref name="enriched"/> under <paramref name="address"/>, replacing whatever
    /// was there: the cache holds one row per address, so a second store is not a second row.
    /// </summary>
    Task StoreAsync(
        string address,
        EnrichedProperty enriched,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken);
}
