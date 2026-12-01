using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Administration;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Core.ServiceTokens.Verification;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.ServiceTokens;

/// <summary>
/// <c>platform.service_token</c>, each method in its own privileged scope, so a caller already holding
/// one cannot call these. See <c>docs/api/shared/service-tokens.md</c>.
/// </summary>
internal sealed partial class ServiceTokenRepository(
    PlatformScopeFactory scopes,
    TimeProvider clock,
    ILogger<ServiceTokenRepository> logger)
    : IServiceTokenVerificationStore, IServiceTokenAdministrationStore
{
    private const string DatabaseFailureMessage = "Failed to access service tokens";

    /// <summary>The unrevoked token for one purpose whose hash matches.</summary>
    /// <returns>The token, or <c>null</c> where no unrevoked row carries that hash.</returns>
    public Task<ActiveServiceToken?> FindActiveByHashAsync(
        ServiceTokenPurpose purpose,
        string tokenHash,
        CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            async database =>
            {
                // SingleOrDefault rather than First: token_hash is unique, so a second
                // row would be a broken invariant worth failing on.
                var active = await Active(database, purpose)
                    .Where(token => token.TokenHash == tokenHash)
                    .Select(token => new { token.Id, token.ExpiresAt })
                    .SingleOrDefaultAsync(cancellationToken);

                return active is null ? null : new ActiveServiceToken(active.Id, Utc(active.ExpiresAt));
            },
            LogDatabaseFailure,
            DatabaseFailureMessage,
            cancellationToken);

    /// <summary>Stamps a token as used now.</summary>
    public Task TouchLastUsedAsync(Guid tokenId, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => database.ServiceTokens
                .Where(token => token.Id == tokenId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(token => token.LastUsedAt, clock.GetUtcNow().UtcDateTime),
                    cancellationToken),
            LogDatabaseFailure,
            DatabaseFailureMessage,
            cancellationToken);

    /// <summary>Stores one minted token's hash and metadata.</summary>
    /// <returns>The new token's id.</returns>
    public Task<Guid> InsertAsync(
        ServiceTokenRegistration registration,
        CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            async database =>
            {
                ArgumentNullException.ThrowIfNull(registration);

                var row = new ServiceToken
                {
                    Name = registration.Name,
                    Purpose = registration.Purpose.WireValue(),
                    TokenHash = registration.TokenHash,
                    ExpiresAt = Utc(registration.ExpiresAt),
                };

                database.ServiceTokens.Add(row);
                await database.SaveChangesAsync(cancellationToken);

                return row.Id;
            },
            LogDatabaseFailure,
            DatabaseFailureMessage,
            cancellationToken);

    /// <summary>Revokes a token.</summary>
    /// <returns><see langword="false"/> where it does not exist or was already revoked.</returns>
    public Task<bool> RevokeAsync(Guid tokenId, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            async database =>
            {
                // The `revoked_at == null` predicate is what makes a second revoke
                // answer false rather than silently restamp a token already dead.
                var revoked = await database.ServiceTokens
                    .Where(token => token.Id == tokenId && token.RevokedAt == null)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(token => token.RevokedAt, clock.GetUtcNow().UtcDateTime),
                        cancellationToken);

                return revoked > 0;
            },
            LogDatabaseFailure,
            DatabaseFailureMessage,
            cancellationToken);

    /// <summary>The unrevoked tokens for one purpose, newest first.</summary>
    public Task<IReadOnlyList<ServiceTokenSummary>> ListActiveAsync(
        ServiceTokenPurpose purpose,
        CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            async database =>
            {
                var rows = await Active(database, purpose)
                    .OrderByDescending(token => token.CreatedAt)
                    .Select(token => new ListedRow(
                        token.Id,
                        token.Name,
                        token.CreatedAt,
                        token.ExpiresAt,
                        token.LastUsedAt))
                    .ToListAsync(cancellationToken);

                return (IReadOnlyList<ServiceTokenSummary>)[.. rows.Select(Summarize)];
            },
            LogDatabaseFailure,
            DatabaseFailureMessage,
            cancellationToken);

    private static ServiceTokenSummary Summarize(ListedRow row) =>
        new(row.Id, row.Name, Utc(row.CreatedAt), Utc(row.ExpiresAt), Utc(row.LastUsedAt));

    private static IQueryable<ServiceToken> Active(PlatformDbContext database, ServiceTokenPurpose purpose)
    {
        var wireValue = purpose.WireValue();

        return database.ServiceTokens
            .AsNoTracking()
            .Where(token => token.Purpose == wireValue && token.RevokedAt == null);
    }

    /// <summary>
    /// The store's <c>timestamptz</c> as the instant <c>Core</c> speaks in — a change of
    /// type, not of value, since Npgsql reads one back as a UTC <c>DateTime</c>.
    /// </summary>
    private static DateTimeOffset Utc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <inheritdoc cref="Utc(DateTime)"/>
    private static DateTimeOffset? Utc(DateTime? value) => value is { } instant ? Utc(instant) : null;

    /// <inheritdoc cref="Utc(DateTime)"/>
    private static DateTime? Utc(DateTimeOffset? value) => value?.UtcDateTime;

    [LoggerMessage(
        EventId = 41,
        Level = LogLevel.Error,
        Message = "Service tokens: database operation failed {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogDatabaseFailure(string? errorCode, string dbMessage, string? hint);

    private sealed record ListedRow(
        Guid Id,
        string Name,
        DateTime CreatedAt,
        DateTime? ExpiresAt,
        DateTime? LastUsedAt);
}
