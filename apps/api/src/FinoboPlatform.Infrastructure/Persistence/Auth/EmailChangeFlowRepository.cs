using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

// Caught outside the scope: the failed transaction must roll back before the failure is judged.

/// <summary>The two email-change kinds of <c>platform.auth_flow</c>, each call in its own backend scope.</summary>
internal sealed partial class EmailChangeFlowRepository(
    PlatformScopeFactory scopes,
    ILogger<EmailChangeFlowRepository> logger) : IEmailChangeFlowRepository
{
    private const string CurrentAddressKind = "email_change_current";

    private const string NewAddressKind = "email_change";

    private static readonly string[] BothStageKinds = [CurrentAddressKind, NewAddressKind];

    /// <inheritdoc/>
    public Task<bool> StartAsync(Guid authUserId, PendingContactChange pendingChange, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pendingChange);

        return InScopeAsync(
            database => ContactChangeFlows.StartAsync(
                database,
                authUserId,
                pendingChange,
                CurrentAddressKind,
                BothStageKinds,
                cancellationToken),
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<PendingContactChange?> ChargeAsync(
        Guid authUserId,
        Guid flowId,
        EmailChangeStage stage,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        var kind = KindOf(stage);

        return InScopeAsync(
            database => ContactChangeFlows.ChargeAsync(database, authUserId, flowId, kind, now, maxAttempts, cancellationToken),
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<bool> AdvanceAsync(PendingContactChange pendingChange, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pendingChange);

        return InScopeAsync(
            async database => await database.AuthFlows
                .Where(row => row.Id == pendingChange.Id && row.Kind == CurrentAddressKind)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(row => row.Kind, NewAddressKind)
                        .SetProperty(row => row.SecretHash, pendingChange.SecretHash)
                        .SetProperty(row => row.Attempts, pendingChange.Attempts)
                        .SetProperty(row => row.ExpiresAt, pendingChange.ExpiresAt.UtcDateTime),
                    cancellationToken) == 1,
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task RefundAsync(Guid flowId, EmailChangeStage stage, CancellationToken cancellationToken)
    {
        var kind = KindOf(stage);

        await InScopeAsync(
            database => ContactChangeFlows.RefundAsync(database, flowId, kind, cancellationToken),
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task ConsumeAsync(Guid flowId, CancellationToken cancellationToken) =>
        await InScopeAsync(
            database => ContactChangeFlows.ConsumeAsync(database, flowId, BothStageKinds, cancellationToken),
            cancellationToken);

    private static string KindOf(EmailChangeStage stage) =>
        stage switch
        {
            EmailChangeStage.CurrentAddress => CurrentAddressKind,
            EmailChangeStage.NewAddress => NewAddressKind,
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, null),
        };

    /// <summary>One flow write as the backend, behind the shared database-failure fence.</summary>
    private Task<T> InScopeAsync<T>(
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            work,
            LogFlowFailed,
            AuthModuleMessages.EmailChangeStoreFailed,
            cancellationToken);

    // Not "Code": the Sentry scrubber drops an exact `code` key, the spelling OTP codes use.
    [LoggerMessage(
        EventId = 47,
        Level = LogLevel.Error,
        Message = "An email-change flow write was refused {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogFlowFailed(string? errorCode, string dbMessage, string? hint);
}
