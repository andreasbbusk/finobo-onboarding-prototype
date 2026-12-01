using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.People;

// Caught outside the scope: the failed transaction must roll back before the failure is judged.

/// <summary>A privileged scope of its own, because the <c>authenticated</c> grant withholds the email column.</summary>
internal sealed partial class PersonContactMirror(
    PlatformScopeFactory scopes,
    ILogger<PersonContactMirror> logger) : IPersonContactMirror
{
    /// <inheritdoc/>
    public Task<bool> MirrorEmailAsync(Guid authUserId, string? email, CancellationToken cancellationToken) =>
        WriteAsync(
            database => Row(database, authUserId).ExecuteUpdateAsync(
                set => set.SetProperty(person => person.Email, email),
                cancellationToken),
            cancellationToken);

    private static IQueryable<Person> Row(PlatformDbContext database, Guid authUserId) =>
        database.People.Where(person => person.AuthUserId == authUserId);

    /// <summary>One mirror write as the backend, behind the shared database-failure fence.</summary>
    private async Task<bool> WriteAsync(
        Func<PlatformDbContext, Task<int>> update,
        CancellationToken cancellationToken)
    {
        var mirrored = await scopes.RunAsBackendAsync(
            update,
            LogMirrorFailed,
            PersonIdentityMessages.MirrorFailed,
            cancellationToken);

        return mirrored > 0;
    }

    // Named "errorCode": the Sentry scrubber drops an exact "code" key, the spelling OTP codes use.
    [LoggerMessage(
        EventId = 36,
        Level = LogLevel.Error,
        Message = "Mirroring the account's contact details onto its person row was refused "
            + "{ErrorCode} {DbMessage} {Hint}")]
    private partial void LogMirrorFailed(string? errorCode, string dbMessage, string? hint);
}
