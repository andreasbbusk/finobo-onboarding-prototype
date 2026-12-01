using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>Reads an account's <c>platform.person</c> contact columns in a scope of its own.</summary>
internal sealed class PersonContactLookup(PlatformScopeFactory scopes) : IPersonContactLookup
{
    /// <inheritdoc/>
    public async Task<PersonContact?> FindContactAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        await using var scope = await scopes.ForUserAsync(authUserId, cancellationToken);

        var contact = await scope.Db.People
            .AsNoTracking()
            .Where(person => person.AuthUserId == authUserId)
            .Select(person => new PersonContact(person.Email, person.Phone, person.PhoneConfirmedAt != null))
            .SingleOrDefaultAsync(cancellationToken);

        await scope.CompleteAsync(cancellationToken);

        return contact;
    }
}
