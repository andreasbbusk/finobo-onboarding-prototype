using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>Finds the account an address is registered on, in a backend scope since the caller has no session.</summary>
internal sealed class PersonAccountLookup(PlatformScopeFactory scopes) : IPersonAccountLookup
{
    /// <summary>How many rows are read before the answer is known to be ambiguous.</summary>
    private const int Enough = 2;

    /// <inheritdoc/>
    public async Task<RegisteredPerson?> FindByAddressAsync(string email, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);

        await using var scope = await scopes.ForBackendAsync(cancellationToken);

        var found = await Matching(scope.Db, email)
            .AsNoTracking()
            .Select(person => new { person.Id, person.AuthUserId })
            .Take(Enough)
            .ToListAsync(cancellationToken);

        await scope.CompleteAsync(cancellationToken);

        // Exactly one or nothing: a guess could reset the wrong account. person_email_unique_idx makes two
        // matches impossible today; the check stays so the lookup never depends on the index.
        return found is [{ AuthUserId: { } accountId } row]
            ? new RegisteredPerson(row.Id, accountId)
            : null;
    }

    // Raw SQL: `ToUpper` is refused by the analyzers, and `ILike` reads `_` in a local part as a wildcard.
    /// <summary>The rows with an account whose address matches, without regard to case.</summary>
    private static IQueryable<Entities.Person> Matching(PlatformDbContext database, string email) =>
        database.People.FromSql(
            $"select * from platform.person where auth_user_id is not null and lower(email) = lower({email})");
}
