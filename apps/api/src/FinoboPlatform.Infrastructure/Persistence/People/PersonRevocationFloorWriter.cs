using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.People;

// Caught outside the scope: the failed transaction must roll back before the failure is judged.

/// <summary>
/// Writes an account's revocation floor in its own backend scope; the caller's update grant
/// withholds the column. See <c>docs/api/shared/auth-guards.md</c>.
/// </summary>
internal sealed partial class PersonRevocationFloorWriter(
    PlatformScopeFactory scopes,
    ILogger<PersonRevocationFloorWriter> logger) : IRevocationFloorWriter
{
    // No person row writes nothing, matching the reader's null for the same row.
    /// <inheritdoc/>
    public Task RaiseFloorAsync(Guid authUserId, DateTimeOffset floor, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => database.People
                .Where(person => person.AuthUserId == authUserId)
                .ExecuteUpdateAsync(
                    set => set.SetProperty(person => person.SessionsValidFrom, floor.UtcDateTime),
                    cancellationToken),
            LogFloorFailed,
            PersonIdentityMessages.RevocationFloorFailed,
            cancellationToken);

    // Not "Code": the Sentry scrubber drops an exact `code` key, the spelling OTP codes use.
    [LoggerMessage(
        EventId = 42,
        Level = LogLevel.Error,
        Message = "Raising the account's revocation floor was refused {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogFloorFailed(string? errorCode, string dbMessage, string? hint);
}
