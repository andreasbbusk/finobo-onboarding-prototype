using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>The <c>password_reset</c> rows of <c>platform.auth_flow</c>, each call in its own backend scope.</summary>
internal sealed partial class PasswordResetFlowRepository(
    PlatformScopeFactory scopes,
    ILogger<PasswordResetFlowRepository> logger) : IPasswordResetFlowRepository
{
    /// <summary>The <c>kind</c> the check constraint on the table closes this store to.</summary>
    private const string PasswordResetKind = "password_reset";

    /// <inheritdoc/>
    public Task<bool> StartAsync(PendingPasswordReset flow, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(flow);

        return InScopeAsync(
            async database =>
            {
                if (!await database.People
                        .AnyAsync(person => person.Id == flow.PersonId, cancellationToken))
                {
                    return false;
                }

                await database.DeleteExpiredAsync(cancellationToken);

                // A restart makes the previous mail's code unredeemable rather than leaving two live.
                await database.AuthFlows
                    .Where(row => row.PersonId == flow.PersonId && row.Kind == PasswordResetKind)
                    .ExecuteDeleteAsync(cancellationToken);

                database.AuthFlows.Add(Row(flow));
                await database.SaveChangesAsync(cancellationToken);

                return true;
            },
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<PendingPasswordReset?> ChargeAsync(
        Guid flowId,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken) =>
        InScopeAsync(
            async database =>
            {
                var charged = await database.AuthFlows
                    .Where(flow => flow.Id == flowId && flow.Kind == PasswordResetKind)
                    .ChargeAsync(now, maxAttempts, cancellationToken);

                return charged == 0 ? null : await ReadAsync(database, flowId, cancellationToken);
            },
            cancellationToken);

    /// <inheritdoc/>
    public async Task CarryForwardAsync(
        Guid flowId,
        string continuationToken,
        CancellationToken cancellationToken) =>
        await InScopeAsync(
                database => database.AuthFlows
                    .Where(flow => flow.Id == flowId)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(flow => flow.ContinuationToken, continuationToken),
                        cancellationToken),
                cancellationToken);

    /// <inheritdoc/>
    public async Task RefundAsync(Guid flowId, CancellationToken cancellationToken) =>
        await InScopeAsync(
                database => database.AuthFlows.RefundAsync(flowId, cancellationToken),
                cancellationToken);

    /// <inheritdoc/>
    public async Task ConsumeAsync(Guid flowId, CancellationToken cancellationToken) =>
        await InScopeAsync(
                database => database.AuthFlows
                    .Where(flow => flow.Id == flowId)
                    .ExecuteDeleteAsync(cancellationToken),
                cancellationToken);

    /// <summary>The reset carrying <paramref name="flowId"/>.</summary>
    private static async Task<PendingPasswordReset?> ReadAsync(
        PlatformDbContext database,
        Guid flowId,
        CancellationToken cancellationToken)
    {
        var row = await database.AuthFlows
            .AsNoTracking()
            .Where(flow => flow.Id == flowId && flow.Kind == PasswordResetKind)
            .Select(flow => new
            {
                flow.Id,
                flow.PersonId,
                flow.Subject,
                flow.ContinuationToken,
                flow.Attempts,
                flow.ExpiresAt,
            })
            .SingleOrDefaultAsync(cancellationToken);

        // Nullable only for the email change; the check constraint fills it for this kind.
        return row is { ContinuationToken: { Length: > 0 } token }
            ? new PendingPasswordReset(
                row.Id,
                row.PersonId,
                row.Subject,
                token,
                row.Attempts,
                Utc(row.ExpiresAt))
            : null;
    }

    // The domain's id, not the column default: the caller gets it back before the row is re-read.
    private static AuthFlow Row(PendingPasswordReset flow) =>
        new()
        {
            Id = flow.Id,
            Kind = PasswordResetKind,
            PersonId = flow.PersonId,
            Subject = flow.Address,
            ContinuationToken = flow.ContinuationToken,
            Attempts = flow.Attempts,
            ExpiresAt = flow.ExpiresAt.UtcDateTime,
        };

    /// <summary>The UTC <c>DateTime</c> Npgsql reads back, as the instant <c>Core</c> speaks in.</summary>
    private static DateTimeOffset Utc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>One flow write as the backend, behind the shared database-failure fence.</summary>
    private Task<T> InScopeAsync<T>(
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            work,
            LogFlowFailed,
            AuthModuleMessages.PasswordResetStoreFailed,
            cancellationToken);

    // ErrorCode, not Code: the Sentry scrubber drops a `code` key as an OTP code.
    [LoggerMessage(
        EventId = 51,
        Level = LogLevel.Error,
        Message = "A password reset flow write was refused {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogFlowFailed(string? errorCode, string dbMessage, string? hint);
}
