using Npgsql;

namespace FinoboPlatform.Migrator;

/// <summary>The runner's journal, in its own schema so no application role can reach it.</summary>
internal static class MigrationJournal
{
    /// <summary>The schema holding the journal table.</summary>
    internal const string Schema = "migration";

    /// <summary>The table one row per applied script is written to.</summary>
    internal const string Table = "applied_script";

    /// <summary>Creates the journal's schema, which the journal table itself does not.</summary>
    internal static async Task EnsureSchemaAsync(
        NpgsqlDataSource dataSource,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        await using var command = dataSource.CreateCommand($"create schema if not exists {Schema}");

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
