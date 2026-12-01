using Npgsql;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// Takes one table grant away for one assertion, the only way to provoke a real <c>42501</c>. The
/// restore is in a <c>finally</c> and both statements run on <see cref="CancellationToken.None"/>, so
/// a cancelled run still restores. <b>Safe only while a collection runs sequentially.</b>
/// </summary>
internal static class PlatformGrants
{
    /// <summary>
    /// Runs <paramref name="work"/> with <paramref name="role"/>'s table-level <c>select</c> on
    /// <paramref name="qualifiedTable"/> revoked, then grants it back. Only a table-level grant comes back:
    /// the revoke also strips the role's column-level <c>select</c> grants on that table, and nothing restores them.
    /// </summary>
    /// <param name="qualifiedTable">Schema-qualified, as in <c>platform.person</c>.</param>
    internal static async Task<T> WithoutSelectAsync<T>(
        this PlatformDatabaseFixture database,
        string qualifiedTable,
        string role,
        Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);

        await AsSchemaOwnerAsync(
            database, $"revoke select on table {qualifiedTable} from {role}", CancellationToken.None);

        try
        {
            return await work();
        }
        finally
        {
            await AsSchemaOwnerAsync(
                database, $"grant select on table {qualifiedTable} to {role}", CancellationToken.None);
        }
    }

    /// <summary>
    /// Issues one statement as the administrator the migrations run as, which the application role
    /// cannot. Interpolated, because <c>grant</c> and <c>revoke</c> take no parameters; callers pass literals.
    /// </summary>
    private static async Task AsSchemaOwnerAsync(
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
