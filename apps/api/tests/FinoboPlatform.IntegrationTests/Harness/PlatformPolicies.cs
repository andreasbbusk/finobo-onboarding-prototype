using FinoboPlatform.IntegrationTests.Persistence;
using Npgsql;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Drops one table's backend policy for one assertion; safe only while the collection runs sequentially.</summary>
internal static class PlatformPolicies
{
    /// <summary>Runs <paramref name="work"/> with <paramref name="table"/>'s backend policy dropped.</summary>
    /// <param name="table">Unqualified, as in <c>person</c>.</param>
    internal static async Task<T> WithoutBackendPolicyAsync<T>(
        this PlatformDatabaseFixture database,
        string table,
        Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(work);

        var policy = PolicyMatrix.BackendPolicyOn(table);

        await AsOwnerAsync(
            database, $"""drop policy "{policy}" on platform.{table}""", CancellationToken.None);

        try
        {
            return await work();
        }
        finally
        {
            // CancellationToken.None so a cancelled run cannot skip the restore.
            await AsOwnerAsync(
                database,
                $"""
                create policy "{policy}" on platform.{table}
                  for all to finobo_definer, service_role using (true) with check (true)
                """,
                CancellationToken.None);
        }
    }

    /// <summary>Runs as the administrator; interpolated because a policy name is an identifier.</summary>
    private static async Task AsOwnerAsync(
        PlatformDatabaseFixture database,
        string statement,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(database.AdministratorConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
