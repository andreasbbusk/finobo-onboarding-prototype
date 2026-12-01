using Npgsql;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// An empty database on the harness's server, for tests that watch the runner itself, so the
/// <c>auth</c> schema under test is the one the runner's bootstrap creates.
/// </summary>
internal sealed class ThrowawayDatabase : IAsyncDisposable
{
    private readonly string _serverConnectionString;
    private readonly string _name;

    private ThrowawayDatabase(string serverConnectionString, string name)
    {
        _serverConnectionString = serverConnectionString;
        _name = name;
    }

    /// <summary>Connects to the throwaway database as the administrator that created it.</summary>
    internal string ConnectionString =>
        new NpgsqlConnectionStringBuilder(_serverConnectionString) { Database = _name }.ConnectionString;

    /// <summary>Creates one, named so a leaked database says which test leaked it.</summary>
    internal static async Task<ThrowawayDatabase> CreateAsync(
        string serverConnectionString,
        string purpose,
        CancellationToken cancellationToken)
    {
        var name = $"probe_{purpose}_{Guid.NewGuid():N}"[..40];
        var database = new ThrowawayDatabase(serverConnectionString, name);

        await ExecuteAsync(serverConnectionString, $"create database {name}", cancellationToken);

        return database;
    }

    /// <summary>Runs one statement inside the throwaway database.</summary>
    internal Task<int> ExecuteAsync(string sql, CancellationToken cancellationToken) =>
        ExecuteAsync(ConnectionString, sql, cancellationToken);

    /// <summary>Reads one scalar out of the throwaway database.</summary>
    /// <exception cref="InvalidOperationException">The statement answered no value.</exception>
    internal async Task<T> ScalarAsync<T>(string sql, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var value = await command.ExecuteScalarAsync(cancellationToken);

        return value is T scalar
            ? scalar
            : throw new InvalidOperationException($"'{sql}' answered no {typeof(T).Name}.");
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        // Npgsql keeps the probe's connections pooled, and a database with one open
        // connection cannot be dropped.
        NpgsqlConnection.ClearAllPools();

        await ExecuteAsync(
            _serverConnectionString,
            $"drop database if exists {_name} with (force)",
            CancellationToken.None);
    }

    private static async Task<int> ExecuteAsync(
        string connectionString,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
