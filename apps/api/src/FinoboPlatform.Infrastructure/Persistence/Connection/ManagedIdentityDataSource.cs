using Azure.Core;
using Npgsql;

namespace FinoboPlatform.Infrastructure.Persistence.Connection;

/// <summary>A data source that authenticates to Azure Database for PostgreSQL with an Entra token.</summary>
public static class ManagedIdentityDataSource
{
    /// <summary>Under the documented five-minute worst-case token lifetime, with room to retry.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(3);

    /// <summary>How soon a failed renewal is tried again.</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(15);

    /// <summary>The connection string for a token-authenticated login, without a password.</summary>
    /// <param name="username">The database principal's name, which is the identity's own name.</param>
    public static string ConnectionString(string host, string database, string username)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);

        return new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Database = database,
            Username = username,
            SslMode = SslMode.VerifyFull,
        }.ConnectionString;
    }

    /// <summary>Builds a data source that renews its access token before it expires.</summary>
    public static NpgsqlDataSource Create(string connectionString, TokenCredential credential) =>
        Create(connectionString, credential, RefreshInterval, RetryInterval);

    /// <summary>The same over caller-chosen intervals, so a test can watch a renewal.</summary>
    internal static NpgsqlDataSource Create(
        string connectionString,
        TokenCredential credential,
        TimeSpan refreshInterval,
        TimeSpan retryInterval)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(credential);

        var builder = new NpgsqlDataSourceBuilder(connectionString);

        builder.UsePeriodicPasswordProvider(
            (_, cancellationToken) => EntraDatabaseToken.PasswordAsync(credential, cancellationToken),
            refreshInterval,
            retryInterval);

        return builder.Build();
    }
}
