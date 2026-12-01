using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Onboarding;

/// <summary><c>platform.bank</c>, each call in its own backend scope.</summary>
internal sealed partial class BankRepository(
    PlatformScopeFactory scopes,
    ILogger<BankRepository> logger) : IBankRepository
{
    /// <inheritdoc/>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    public async Task<StoredBanks> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await scopes.RunAsBackendAsync(
            database => database.Banks
                .AsNoTracking()
                .Select(row => new { row.Name, row.HubspotValue, row.UpdatedAt })
                .ToListAsync(cancellationToken),
            LogReadFailed,
            OnboardingMessages.BanksReadFailed,
            cancellationToken);

        return new StoredBanks(
            [.. rows.Select(row => new BankOption(row.Name, row.HubspotValue))],
            rows.Count == 0 ? null : new DateTimeOffset(rows.Min(row => row.UpdatedAt), TimeSpan.Zero));
    }

    /// <inheritdoc/>
    /// <exception cref="InternalErrorException">The replace failed in the database, and nothing was changed.</exception>
    public Task ReplaceAsync(IReadOnlyList<BankOption> banks, DateTimeOffset refreshedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(banks);

        var updatedAt = refreshedAt.UtcDateTime;

        return scopes.RunAsBackendAsync(
            async database =>
            {
                // A second refresh waits here instead of inserting the same names and failing on the key; reads still run.
                await database.Database.ExecuteSqlAsync(
                    $"lock table platform.bank in share row exclusive mode",
                    cancellationToken);
                await database.Banks.ExecuteDeleteAsync(cancellationToken);
                database.Banks.AddRange(banks.Select(bank => new Bank
                {
                    Name = bank.Name,
                    HubspotValue = bank.HubSpotValue,
                    UpdatedAt = updatedAt,
                }));

                return await database.SaveChangesAsync(cancellationToken);
            },
            LogReplaceFailed,
            OnboardingMessages.BanksStoreFailed,
            cancellationToken);
    }

    [LoggerMessage(
        EventId = 83,
        Level = LogLevel.Error,
        Message = "Onboarding: failed to read the bank list {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogReadFailed(string? errorCode, string dbMessage, string? hint);

    [LoggerMessage(
        EventId = 84,
        Level = LogLevel.Error,
        Message = "Onboarding: failed to store the bank list {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogReplaceFailed(string? errorCode, string dbMessage, string? hint);
}
