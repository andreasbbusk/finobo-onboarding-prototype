using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>The <c>phone_change</c> rows of <c>platform.auth_flow</c>, each call in its own backend scope.</summary>
internal sealed partial class PhoneChangeFlowRepository(
    PlatformScopeFactory scopes,
    ILogger<PhoneChangeFlowRepository> logger) : IPhoneChangeFlowRepository
{
    private const string PhoneChangeKind = "phone_change";

    private static readonly string[] PhoneChangeKinds = [PhoneChangeKind];

    /// <inheritdoc/>
    public Task<bool> StartAsync(Guid authUserId, PendingContactChange pendingChange, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pendingChange);

        return InScopeAsync(
            database => ContactChangeFlows.StartAsync(
                database,
                authUserId,
                pendingChange,
                PhoneChangeKind,
                PhoneChangeKinds,
                cancellationToken),
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<PendingContactChange?> ChargeAsync(
        Guid authUserId,
        Guid flowId,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken) =>
        InScopeAsync(
            database => ContactChangeFlows.ChargeAsync(
                database, authUserId, flowId, PhoneChangeKind, now, maxAttempts, cancellationToken),
            cancellationToken);

    /// <inheritdoc/>
    public async Task RefundAsync(Guid flowId, CancellationToken cancellationToken) =>
        await InScopeAsync(
            database => ContactChangeFlows.RefundAsync(database, flowId, PhoneChangeKind, cancellationToken),
            cancellationToken);

    // The authenticated column grant withholds both phone columns, so the write runs as the backend.
    /// <inheritdoc/>
    public Task<PhoneChangeConfirmation> ConfirmAsync(
        Guid authUserId,
        PendingContactChange pendingChange,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pendingChange);

        return InScopeAsync(
            async database =>
            {
                // Two confirms for one person queue here instead of deadlocking on each other's flow rows.
                // No key update, so a concurrent start's foreign-key insert is not blocked.
                var lockedPersonIds = await database.Database
                    .SqlQuery<Guid>(
                        $"""select id as "Value" from platform.person where auth_user_id = {authUserId} for no key update""")
                    .ToListAsync(cancellationToken);

                if (lockedPersonIds.Count == 0)
                {
                    return PhoneChangeConfirmation.NoPerson;
                }

                // Deleted before the write, so a flow a restart or a concurrent confirm already spent writes nothing.
                if (await ContactChangeFlows.Owned(database, authUserId, pendingChange.Id, PhoneChangeKind)
                    .ExecuteDeleteAsync(cancellationToken) == 0)
                {
                    return PhoneChangeConfirmation.FlowGone;
                }

                // The lock holds the row, so the write always finds it.
                await WritePhoneAsync(database, authUserId, pendingChange.NewValue, cancellationToken);

                await ContactChangeFlows.DeleteOpenAsync(database, authUserId, PhoneChangeKinds, cancellationToken);

                return PhoneChangeConfirmation.Written;
            },
            cancellationToken);
    }

    // DateTime.UtcNow inside the expression translates to now(), the database clock.
    private static Task<int> WritePhoneAsync(
        PlatformDbContext database,
        Guid authUserId,
        string phone,
        CancellationToken cancellationToken) =>
        database.People
            .Where(person => person.AuthUserId == authUserId)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(person => person.Phone, phone)
                    .SetProperty(person => person.PhoneConfirmedAt, _ => DateTime.UtcNow),
                cancellationToken);

    /// <summary>One unit of flow work as the backend, behind the shared database-failure fence.</summary>
    private Task<T> InScopeAsync<T>(
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            work,
            LogFlowFailed,
            AuthModuleMessages.PhoneChangeStoreFailed,
            cancellationToken);

    // ErrorCode because the Sentry scrubber drops an exact `code` key.
    [LoggerMessage(
        EventId = 57,
        Level = LogLevel.Error,
        Message = "A phone-change flow write was refused {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogFlowFailed(string? errorCode, string dbMessage, string? hint);
}
