using System.Text.Json;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Address;

/// <summary>
/// <c>platform.property_enrichment_cache</c>, both operations in a backend scope and neither throwing
/// for a database failure, as <see cref="IEnrichmentCache"/> promises. See <c>docs/api/modules/address.md</c>.
/// </summary>
internal sealed partial class EnrichmentCacheRepository(
    PlatformScopeFactory scopes,
    ILogger<EnrichmentCacheRepository> logger,
    TimeProvider clock) : IEnrichmentCache
{
    /// <summary>Looks an address up in the cache.</summary>
    /// <returns>The cached property, or <c>null</c> on a miss, an expiry or a database failure.</returns>
    public async Task<EnrichedProperty?> FindAsync(string address, CancellationToken cancellationToken)
    {
        try
        {
            var stored = await StoredAsync(address, cancellationToken);

            return stored is null ? null : Readable(stored);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            DbFailure.Log(failure, LogLookupFailed);

            return null;
        }
    }

    /// <summary>Caches an enriched property, and logs a failure to store it.</summary>
    public async Task StoreAsync(
        string address,
        EnrichedProperty enriched,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(enriched);

        try
        {
            await UpsertAsync(address, enriched, expiresAt, cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            DbFailure.Log(failure, LogWriteFailed);
        }
    }

    private Task<string?> StoredAsync(string address, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        // The address key allows one row, and the read still orders newest first so it never answers from
        // whichever row Postgres returns first. The upsert refreshes created_at, so newest is freshest.
        return scopes.RunAsBackendAsync(
            database => database.PropertyEnrichmentCaches
                .AsNoTracking()
                .Where(row => row.Address == address && row.ExpiresAt > now)
                .OrderByDescending(row => row.CreatedAt)
                .Select(row => row.PropertyData)
                .FirstOrDefaultAsync(cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// One statement: <c>on conflict</c> replaces the row atomically, so two callers enriching one address
    /// cannot both insert. It refreshes <c>created_at</c>, the ordering the lookup reads.
    /// </summary>
    private async Task UpsertAsync(
        string address,
        EnrichedProperty property,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var propertyData = PersistenceJson.Serialize(property);
        var expiry = expiresAt.UtcDateTime;

        // Bound as text and cast in the statement, so nothing about the column depends on how the
        // parameter was typed.
        await scopes.RunAsBackendAsync(
            database => database.Database.ExecuteSqlInterpolatedAsync(
                $"""
                insert into platform.property_enrichment_cache
                       (address, bbr_number, property_data, expires_at)
                values ({address}, {property.BbrNumber}, cast({propertyData} as jsonb), {expiry})
                on conflict (address) do update
                   set bbr_number    = excluded.bbr_number,
                       property_data = excluded.property_data,
                       expires_at    = excluded.expires_at,
                       created_at    = now()
                """,
                cancellationToken),
            cancellationToken);
    }

    /// <summary>The stored blob, where it still matches the contract.</summary>
    /// <returns>The property, or <c>null</c> — an older shape is a miss, not an error.</returns>
    private static EnrichedProperty? Readable(string stored)
    {
        EnrichedProperty? property;

        try
        {
            property = PersistenceJson.Deserialize<EnrichedProperty>(stored);
        }
        catch (JsonException)
        {
            return null;
        }

        return property is not null && EnrichedPropertyRules.Satisfied(property) ? property : null;
    }

    [LoggerMessage(
        EventId = 23,
        Level = LogLevel.Warning,
        Message = "Enrich: enrichment cache lookup failed (non-fatal) {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogLookupFailed(string? errorCode, string dbMessage, string? hint);

    [LoggerMessage(
        EventId = 24,
        Level = LogLevel.Warning,
        Message = "Enrich: failed to cache enriched property (non-fatal) {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogWriteFailed(string? errorCode, string dbMessage, string? hint);
}
