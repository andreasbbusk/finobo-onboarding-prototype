using DbUp.Engine;
using DbUp.Engine.Output;
using FinoboPlatform.Migrator;
using Npgsql;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Applies the schema through the deployment's own runner, so tests and production share one path.</summary>
internal static class PlatformSchema
{
    /// <summary>Runs the upgrade against an already-raised database.</summary>
    /// <param name="log">For a test that asserts on what the runner logs.</param>
    /// <param name="maintenanceConnectionString">Where logins are registered; the server's <c>postgres</c> when null.</param>
    /// <returns>The phase that failed, or null when every phase succeeded.</returns>
    internal static async Task<DatabaseUpgradeResult?> RunAsync(
        string connectionString,
        MigratorCommand command,
        CancellationToken cancellationToken,
        IUpgradeLog? log = null,
        string? maintenanceConnectionString = null)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var maintenanceDataSource = NpgsqlDataSource.Create(
            maintenanceConnectionString
            ?? new MigratorSettings(connectionString, ManagedIdentityClientId: null)
                .ForMaintenanceDatabase().ConnectionString);

        return await new SchemaUpgrade(dataSource, maintenanceDataSource, log ?? new NoOpUpgradeLog())
            .RunAsync(command, cancellationToken);
    }

    /// <summary>The same, for a caller that treats a failure as a broken harness.</summary>
    /// <exception cref="InvalidOperationException">A script failed — named, with its cause.</exception>
    internal static async Task ApplyAsync(string connectionString, CancellationToken cancellationToken)
    {
        var failure = await RunAsync(
            connectionString,
            new MigratorCommand(SeedDevelopmentData: false, RuntimePrincipal: null),
            cancellationToken);

        if (failure is not null)
        {
            throw new InvalidOperationException(
                $"The schema runner failed on '{failure.ErrorScript?.Name}'.",
                failure.Error);
        }
    }
}
