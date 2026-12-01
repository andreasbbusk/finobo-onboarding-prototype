using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Modules.Person.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace FinoboPlatform.Infrastructure.Persistence.People;

/// <summary>
/// <c>platform.person</c> and the consent objects, every operation in the caller's own
/// <c>authenticated</c> scope. See <c>docs/api/modules/person.md</c>.
/// </summary>
internal sealed partial class PersonRepository(
    PlatformScopeFactory scopes,
    ConsentRpc consents,
    ILogger<PersonRepository> logger) : IPersonRepository
{
    /// <summary>What <c>append_consent_event</c> raises for a caller with no person row.</summary>
    private const string NoPersonRow = "P0002";

    /// <summary>The caller's own profile.</summary>
    /// <returns>The profile, or <c>null</c> where the caller has no person row.</returns>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    public Task<PersonProfile?> FindAsync(Guid authUserId, CancellationToken cancellationToken) =>
        scopes.RunAsUserAsync(
            authUserId,
            async database => ProfileOf(
                await Row(database, authUserId).AsNoTracking().SingleOrDefaultAsync(cancellationToken)),
            LogReadFailed,
            PersonMessages.ReadFailed,
            cancellationToken);

    /// <summary>Applies a patch to the caller's own profile.</summary>
    /// <returns>The updated profile, or <c>null</c> where the caller has no person row.</returns>
    /// <exception cref="ForbiddenException">The column-level UPDATE grant refused a patched column.</exception>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    public Task<PersonProfile?> UpdateAsync(
        Guid authUserId,
        PersonPatch patch,
        CancellationToken cancellationToken) =>
        WritingAsUserAsync(
            authUserId,
            database => ApplyAsync(database, authUserId, patch, cancellationToken),
            cancellationToken);

    /// <summary>The caller's consent decisions, unrecognised types dropped.</summary>
    /// <returns>The decisions, or <c>null</c> where the caller has no person row.</returns>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    public Task<IReadOnlyList<ConsentDecision>?> ListConsentsAsync(
        Guid authUserId,
        CancellationToken cancellationToken) =>
        scopes.RunAsUserAsync(
            authUserId,
            database => ReadConsentsAsync(database, authUserId, cancellationToken),
            LogReadFailed,
            PersonMessages.ReadFailed,
            cancellationToken);

    // Caught outside the scope: the failed transaction must roll back before the failure is judged, and
    // a catch inside would let CompleteAsync commit it.
    /// <summary>Appends one consent event for the caller.</summary>
    /// <returns>The stored decision, or <c>null</c> where the caller has no person row.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    public async Task<ConsentDecision?> AppendConsentAsync(
        Guid authUserId,
        ConsentType type,
        bool granted,
        string source,
        CancellationToken cancellationToken)
    {
        try
        {
            return await scopes.RunAsUserAsync(
                    authUserId,
                    _ => AppendAsync(type, granted, source, cancellationToken),
                    cancellationToken);
        }
        catch (PostgresException refusal) when (refusal.SqlState == NoPersonRow)
        {
            return null;
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw DbFailure.Failed(failure, LogWriteFailed, PersonMessages.WriteFailed);
        }
    }

    // Reads use the fenced overload: RLS filters rows on SELECT rather than refusing, so a 42501 on a
    // read is a dropped grant and stays the 500 that pages, never a 403.

    /// <summary>
    /// The write path, on the plain unit of work so the UPDATE grant's refusal becomes a 403 before the
    /// fence sanitizes it into a 500. <c>internal</c> so a test can send its own statement.
    /// </summary>
    internal async Task<T> WritingAsUserAsync<T>(
        Guid authUserId,
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken)
    {
        try
        {
            return await scopes.RunAsUserAsync(authUserId, work, cancellationToken);
        }
        catch (Exception refusal) when (SqlState.Is(refusal, SqlState.InsufficientPrivilege))
        {
            // The cause never reaches the client and a 4xx never reaches Sentry, so this
            // line is the only record of it, and it names nothing about the caller.
            LogRefused(refusal);

            throw new ForbiddenException();
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw DbFailure.Failed(failure, LogWriteFailed, PersonMessages.WriteFailed);
        }
    }

    // A tracked update rather than ExecuteUpdate: EF sends only the columns the patch
    // actually changed, which is what keeps the statement inside the column-level grant.
    private static async Task<PersonProfile?> ApplyAsync(
        PlatformDbContext database,
        Guid authUserId,
        PersonPatch patch,
        CancellationToken cancellationToken)
    {
        var row = await Row(database, authUserId).SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        Apply(patch, row);
        await database.SaveChangesAsync(cancellationToken);

        return ProfileOf(row);
    }

    private static void Apply(PersonPatch patch, Person row)
    {
        patch.FirstName.ApplyTo(value => row.FirstName = value);
        patch.LastName.ApplyTo(value => row.LastName = value);
        patch.Address.ApplyTo(value => row.Address = value);
        patch.ZipCode.ApplyTo(value => row.ZipCode = value);
        patch.City.ApplyTo(value => row.City = value);
    }

    private static async Task<IReadOnlyList<ConsentDecision>?> ReadConsentsAsync(
        PlatformDbContext database,
        Guid authUserId,
        CancellationToken cancellationToken)
    {
        var personId = await Row(database, authUserId)
            .Select(person => (Guid?)person.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (personId is null)
        {
            return null;
        }

        var rows = await database.Consents
            .Where(consent => consent.PersonId == personId)
            .Select(consent => new ConsentRow(consent.ConsentType, consent.Granted))
            .ToListAsync(cancellationToken);

        return [.. Decisions(rows)];
    }

    private async Task<ConsentDecision?> AppendAsync(
        ConsentType type,
        bool granted,
        string source,
        CancellationToken cancellationToken)
    {
        var stored = await consents
            .AppendConsentEvent(type.WireValue(), granted, source, cancellationToken);

        return new ConsentDecision(type, stored.Granted);
    }

    private static IEnumerable<ConsentDecision> Decisions(IEnumerable<ConsentRow> rows)
    {
        foreach (var row in rows)
        {
            if (ConsentTypes.TryParse(row.ConsentType, out var type))
            {
                yield return new ConsentDecision(type, row.Granted ?? false);
            }
        }
    }

    private static IQueryable<Person> Row(PlatformDbContext database, Guid authUserId) =>
        database.People.Where(person => person.AuthUserId == authUserId);

    private static PersonProfile? ProfileOf(Person? row) =>
        row is null
            ? null
            : new PersonProfile
            {
                Id = row.Id,
                FirstName = row.FirstName,
                LastName = row.LastName,
                Address = row.Address,
                ZipCode = row.ZipCode,
                City = row.City,
                Email = row.Email,
                Phone = row.Phone,
            };

    [LoggerMessage(
        EventId = 20,
        Level = LogLevel.Warning,
        Message = "the database refused a person-module statement for the caller")]
    private partial void LogRefused(Exception failure);

    // Named "errorCode": the Sentry scrubber drops an exact "code" key, and DbFailure already keeps
    // Postgres's `detail` out of dbMessage.
    [LoggerMessage(
        EventId = 21,
        Level = LogLevel.Error,
        Message = "Person: failed to read {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogReadFailed(string? errorCode, string dbMessage, string? hint);

    [LoggerMessage(
        EventId = 22,
        Level = LogLevel.Error,
        Message = "Person: failed to write {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogWriteFailed(string? errorCode, string dbMessage, string? hint);

    /// <summary>The two columns of <c>platform.consent</c> this module reads.</summary>
    private sealed record ConsentRow(string? ConsentType, bool? Granted);
}
