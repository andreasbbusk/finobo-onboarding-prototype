using FinoboPlatform.Infrastructure.Persistence.Connection;
using Npgsql;

namespace FinoboPlatform.Migrator;

/// <summary>Where the runner connects: a connection string, or the four <c>Migrator__</c> managed-identity values.</summary>
/// <param name="ConnectionString">The database to upgrade.</param>
/// <param name="ManagedIdentityClientId">
/// The identity whose access token is the password, or null when the connection string has one.
/// </param>
internal sealed record MigratorSettings(string ConnectionString, string? ManagedIdentityClientId)
{
    private const string ConnectionStringVariable = "ConnectionStrings__Platform";

    private const string HostVariable = "Migrator__Host";

    private const string DatabaseVariable = "Migrator__Database";

    private const string ClientIdVariable = "Migrator__ManagedIdentityClientId";

    /// <summary>
    /// The database principal's name: the token is requested for the client id, but the server
    /// matches the login by this name.
    /// </summary>
    private const string PrincipalVariable = "Migrator__ManagedIdentityPrincipal";

    // Azure keeps pgaadauth_create_principal in this database only.
    private const string MaintenanceDatabase = "postgres";

    /// <summary>The same server, login and identity, connected to the maintenance database.</summary>
    internal MigratorSettings ForMaintenanceDatabase() =>
        this with
        {
            ConnectionString = new NpgsqlConnectionStringBuilder(ConnectionString)
            {
                Database = MaintenanceDatabase,
            }.ConnectionString,
        };

    /// <summary>Reads the environment.</summary>
    /// <exception cref="MigratorUsageException">Neither form of configuration is complete.</exception>
    internal static MigratorSettings FromEnvironment() => From(Environment.GetEnvironmentVariable);

    /// <summary>Reads one configuration source, so the binding can be exercised without one.</summary>
    /// <param name="read">Answers a variable's value, or null where it is unset.</param>
    /// <exception cref="MigratorUsageException">Neither form of configuration is complete.</exception>
    internal static MigratorSettings From(Func<string, string?> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        var configured = read(ConnectionStringVariable);

        return string.IsNullOrWhiteSpace(configured)
            ? ManagedIdentity(read)
            : new MigratorSettings(configured, ManagedIdentityClientId: null);
    }

    private static MigratorSettings ManagedIdentity(Func<string, string?> read)
    {
        var host = read(HostVariable);
        var database = read(DatabaseVariable);
        var clientId = read(ClientIdVariable);
        var principal = read(PrincipalVariable);

        if (string.IsNullOrWhiteSpace(host)
            || string.IsNullOrWhiteSpace(database)
            || string.IsNullOrWhiteSpace(clientId)
            || string.IsNullOrWhiteSpace(principal))
        {
            throw new MigratorUsageException(
                $"No database configured. Set {ConnectionStringVariable}, or all of {HostVariable}, " +
                $"{DatabaseVariable}, {ClientIdVariable} and {PrincipalVariable}.");
        }

        return new MigratorSettings(
            ManagedIdentityDataSource.ConnectionString(host, database, principal),
            clientId);
    }
}
