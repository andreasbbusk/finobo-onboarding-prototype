using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace FinoboPlatform.Infrastructure.Persistence.People;

/// <summary>The account-to-person link, each call in its own privileged scope.</summary>
internal sealed partial class PersonProvisioner(
    PlatformScopeFactory scopes,
    ILogger<PersonProvisioner> logger) : IPersonProvisioner
{
    /// <summary><c>on conflict</c>, not read-then-write, so two requests racing on one account cannot both insert.</summary>
    private const string InsertUnlessLinked =
        """
        insert into platform.person (auth_user_id, first_name, last_name, email, phone)
        values (@auth_user_id, @first_name, @last_name, @email, @phone)
        on conflict (auth_user_id) do nothing
        """;

    /// <summary><c>auth_user_id is null</c> and a matching email, in one statement, so a resent invite cannot take the link.</summary>
    private const string LinkUnlinkedPerson =
        """
        update platform.person
           set auth_user_id = @auth_user_id
         where id = @person_id
           and auth_user_id is null
           and lower(email) = lower(@email)
        """;

    /// <summary>A row nothing owns yet; the id is passed in so no read-back is needed.</summary>
    private const string InsertUnclaimed =
        """
        insert into platform.person (id, first_name, last_name, email, phone, claim_expires_at)
        values (@id, @first_name, @last_name, @email, @phone, @claim_expires_at)
        """;

    private const string ProvisionStep = "provision";
    private const string CreateStep = "create";

    /// <summary>
    /// Not the <c>on conflict (auth_user_id)</c> arbiter, so a race that also shares the
    /// address is refused here even though the winning insert already owns the account.
    /// </summary>
    private const string EmailUniqueIndex = "person_email_unique_idx";

    private const string LinkStep = "link";
    private const string UnlinkStep = "unlink";

    /// <inheritdoc/>
    public async Task<Guid> ProvisionAsync(ProvisionedIdentity identity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identity);

        try
        {
            return await AsBackendAsync(
                    database => CreateOrFindAsync(database, identity, cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (IsEmailRace(failure))
        {
            // The loser's transaction is already aborted. A new scope reads the winner.
            // No row for this account means the address belongs to someone else, and
            // linking by address is forbidden.
            return await FindLinkedPersonAsync(identity.AuthUserId, cancellationToken)
                ?? throw Failed(ProvisionStep, failure);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(ProvisionStep, failure);
        }
    }

    /// <inheritdoc/>
    public async Task<Guid> CreateAsync(UnclaimedPerson person, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);

        var personId = Guid.NewGuid();

        try
        {
            await AsBackendAsync(
                    database => Execute(database, InsertUnclaimed, cancellationToken,
                        RpcParameter.Uuid("id", personId),
                        RpcParameter.Text("first_name", person.FirstName),
                        RpcParameter.Text("last_name", person.LastName),
                        RpcParameter.Text("email", person.Contact.Email),
                        RpcParameter.Text("phone", person.Contact.Phone),
                        RpcParameter.TimestampTz("claim_expires_at", person.ClaimExpiresAt)),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(CreateStep, failure);
        }

        return personId;
    }

    /// <inheritdoc/>
    public async Task LinkAsync(Guid personId, Guid authUserId, string email, CancellationToken cancellationToken)
    {
        int linked;

        try
        {
            linked = await AsBackendAsync(
                    database => Execute(database, LinkUnlinkedPerson, cancellationToken,
                        RpcParameter.Uuid("person_id", personId),
                        RpcParameter.Uuid("auth_user_id", authUserId),
                        RpcParameter.Text("email", email)),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(LinkStep, failure);
        }

        if (linked == 0)
        {
            throw new ConflictException(PersonIdentityMessages.PersonNotLinkable);
        }
    }

    /// <inheritdoc/>
    public async Task UnlinkAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        try
        {
            await AsBackendAsync(
                    database => database.People
                        .Where(person => person.AuthUserId == authUserId)
                        .ExecuteUpdateAsync(
                            set => set.SetProperty(person => person.AuthUserId, (Guid?)null),
                            cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(UnlinkStep, failure);
        }
    }

    private static async Task<Guid> CreateOrFindAsync(
        PlatformDbContext database,
        ProvisionedIdentity identity,
        CancellationToken cancellationToken)
    {
        await Execute(
                database,
                InsertUnlessLinked,
                cancellationToken,
                RpcParameter.Uuid("auth_user_id", identity.AuthUserId),
                RpcParameter.Text("first_name", identity.FirstName),
                RpcParameter.Text("last_name", identity.LastName),
                RpcParameter.Text("email", identity.Contact.Email),
                RpcParameter.Text("phone", identity.Contact.Phone));

        // Read back, not returned by the insert: the losing call inserts nothing and still owes the winner's id.
        return await database.People
            .AsNoTracking()
            .Where(person => person.AuthUserId == identity.AuthUserId)
            .Select(person => person.Id)
            .SingleAsync(cancellationToken);
    }

    private Task<Guid?> FindLinkedPersonAsync(Guid authUserId, CancellationToken cancellationToken) =>
        AsBackendAsync(
            database => database.People
                .AsNoTracking()
                .Where(person => person.AuthUserId == authUserId)
                .Select(person => (Guid?)person.Id)
                .SingleOrDefaultAsync(cancellationToken),
            cancellationToken);

    private static bool IsEmailRace(Exception failure) =>
        SqlState.Is(failure, SqlState.UniqueViolation, EmailUniqueIndex);

    private static Task<int> Execute(
        PlatformDbContext database,
        string sql,
        CancellationToken cancellationToken,
        params NpgsqlParameter[] parameters) =>
        database.Database.ExecuteSqlRawAsync(sql, parameters, cancellationToken);

    // Caught outside the scope: the failed transaction must roll back before the failure is judged.
    private async Task<T> AsBackendAsync<T>(
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken)
    {
        await using var scope = await scopes.ForBackendAsync(cancellationToken);

        var result = await work(scope.Db);
        await scope.CompleteAsync(cancellationToken);

        return result;
    }

    private InternalErrorException Failed(string step, Exception failure) =>
        DbFailure.Failed(
            failure,
            (errorCode, dbMessage, hint) => LogLinkWriteFailed(step, errorCode, dbMessage, hint),
            PersonIdentityMessages.ProvisioningFailed);

    // Named "errorCode": the Sentry scrubber drops an exact "code" key, the spelling OTP codes use.
    [LoggerMessage(
        EventId = 35,
        Level = LogLevel.Error,
        Message = "The account-to-person link was refused {Step} {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogLinkWriteFailed(string step, string? errorCode, string dbMessage, string? hint);
}
