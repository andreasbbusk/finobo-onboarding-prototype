using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinoboPlatform.Infrastructure.Persistence.Connection;

/// <summary>
/// The three things that must hold before the first request. Each would leave RLS silently
/// ineffective rather than broken. See <c>docs/api/reference/data-layer.md</c>.
/// </summary>
public static class PlatformStartupChecks
{
    private const string ConnectedRoleSql = """select current_user::text as "Value" """;

    private const string PersonOwnerSql =
        """
        select pg_catalog.pg_get_userbyid(person.relowner)::text as "Value"
          from pg_catalog.pg_class as person
          join pg_catalog.pg_namespace as owning_schema on owning_schema.oid = person.relnamespace
         where owning_schema.nspname = 'platform'
           and person.relname = 'person'
        """;

    /// <summary>
    /// Rejects the two pool settings that break transaction-local session state. Called
    /// from <see cref="PlatformConnection.SessionMode"/>, so every path runs it.
    /// </summary>
    internal static void VerifySessionPooling(NpgsqlConnectionStringBuilder connection)
    {
        if (connection.Multiplexing)
        {
            throw new InvalidOperationException(
                "Multiplexing is enabled on the platform connection string. Multiplexing " +
                "explicitly breaks session state, so `set local role` and " +
                "`request.jwt.claims` cannot be relied on to reach the statements they " +
                "were set for. Remove it from the configured connection string.");
        }

        if (connection.NoResetOnClose)
        {
            throw new InvalidOperationException(
                "No Reset On Close is enabled on the platform connection string. Connection " +
                "state then survives the return to the pool, so anything left on the " +
                "connection leaks into the next unit of work. It is correct only for a " +
                "transaction-mode pooler, which this connection is not built for.");
        }
    }

    /// <summary>
    /// Fails if the application connects as the owner of <c>platform.person</c>, whose DDL
    /// rights no request needs.
    /// </summary>
    public static async Task VerifyConnectedRoleAsync(
        PlatformDbContext db,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        var identity = await ReadIdentityAsync(db, cancellationToken);

        EnsureRoleIsNotTheOwner(identity.ConnectedRole, identity.PersonOwner);
    }

    // In a transaction with no role: the armed tripwire refuses commands outside one, and current_user
    // has to be read before any `set local role`. Do not route this through PlatformScopeFactory.
    private static async Task<ConnectedIdentity> ReadIdentityAsync(
        PlatformDbContext db,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db
            .BeginScopeTransactionAsync(cancellationToken);

        try
        {
            var connectedRole = await ScalarAsync(db, ConnectedRoleSql, cancellationToken);
            var owner = await ScalarAsync(db, PersonOwnerSql, cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return new ConnectedIdentity(connectedRole, owner);
        }
        finally
        {
            db.ClearScopeTransaction();
        }
    }

    private static void EnsureRoleIsNotTheOwner(string? connectedRole, string? owner)
    {
        if (owner is null)
        {
            throw new InvalidOperationException(
                "platform.person does not exist, so the connected role cannot be checked " +
                "against its owner. The schema runner has not been applied to this database.");
        }

        if (string.Equals(connectedRole, owner, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The application is connected as '{connectedRole}', which owns " +
                "platform.person and every other table in the schema. That connection can " +
                "drop, alter and re-own them, which no request needs, and under forced " +
                "row-level security it can read none of their rows anyway. " +
                "Connect as finobo_app.");
        }
    }

    private static Task<string?> ScalarAsync(
        PlatformDbContext db,
        string sql,
        CancellationToken cancellationToken) =>
        db.Database.SqlQueryRaw<string?>(sql).SingleOrDefaultAsync(cancellationToken);

    private sealed record ConnectedIdentity(string? ConnectedRole, string? PersonOwner);
}
