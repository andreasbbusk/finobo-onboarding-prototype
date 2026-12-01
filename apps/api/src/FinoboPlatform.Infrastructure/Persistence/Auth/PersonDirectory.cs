using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>
/// Reads the caller's own <c>platform.person</c> row on the request's shared context, so it runs
/// inside the caller's <see cref="PlatformScope"/>, whose policies make the answer safe.
/// </summary>
internal sealed partial class PersonDirectory(
    PlatformDbContext db,
    ILogger<PersonDirectory> logger) : IPersonDirectory
{
    /// <summary>The caller's person id.</summary>
    /// <returns>The id, or <c>null</c> where the caller has no person row.</returns>
    /// <exception cref="InternalErrorException">The lookup failed in the database.</exception>
    public async Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        try
        {
            return await db.People
                .Where(person => person.AuthUserId == authUserId)
                // SingleOrDefault, not FirstOrDefault: person.auth_user_id is unique, so a
                // second row is a broken invariant and failing beats picking one.
                .Select(person => (Guid?)person.Id)
                .SingleOrDefaultAsync(cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw DbFailure.Failed(failure, LogLookupFailed, AuthMessages.PersonLookupFailed);
        }
    }

    // Named "errorCode": the Sentry scrubber drops an exact "code" key, and DbFailure already keeps
    // Postgres's `detail` out of dbMessage.
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Error,
        Message = "Person directory: failed to resolve the person {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogLookupFailed(string? errorCode, string dbMessage, string? hint);
}
