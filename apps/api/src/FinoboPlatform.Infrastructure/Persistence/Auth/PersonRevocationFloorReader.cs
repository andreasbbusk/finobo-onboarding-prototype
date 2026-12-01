using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>Reads <c>platform.person.sessions_valid_from</c> in its own caller scope.</summary>
internal sealed class PersonRevocationFloorReader(PlatformScopeFactory scopes) : IRevocationFloorReader
{
    /// <inheritdoc/>
    public async Task<DateTimeOffset?> FindFloorAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        await using var scope = await scopes.ForUserAsync(authUserId, cancellationToken);

        var floor = await scope.Db.People
            .AsNoTracking()
            .Where(person => person.AuthUserId == authUserId)
            .Select(person => person.SessionsValidFrom)
            .SingleOrDefaultAsync(cancellationToken);

        await scope.CompleteAsync(cancellationToken);

        // Kind forced to UTC, so an unspecified DateTime cannot make the conversion throw.
        return floor is { } recorded
            ? new DateTimeOffset(DateTime.SpecifyKind(recorded, DateTimeKind.Utc))
            : null;
    }
}
