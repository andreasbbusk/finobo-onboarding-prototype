using DbUp.Engine.Output;

namespace FinoboPlatform.Migrator;

/// <summary>The runner's entry point.</summary>
// Not top-level statements: a second global `Program` is CS0433 in the integration tests.
internal static class MigratorProgram
{
    /// <summary>Applies the schema, and answers the exit code the deployment reads.</summary>
    /// <returns>0 on success, 2 for a usage mistake, 1 for anything else.</returns>
    internal static async Task<int> Main(string[] arguments)
    {
        try
        {
            return await UpgradeAsync(arguments);
        }
        catch (MigratorUsageException usage)
        {
            await Console.Error.WriteLineAsync(usage.Message);
            await Console.Error.WriteLineAsync(MigratorCommand.Usage);

            return 2;
        }
        catch (Exception failure)
        {
            // The message and not the stack: every failure reaching here is one an operator
            // acts on — a mistyped flag, an unreachable database, a script that will not apply.
            await Console.Error.WriteLineAsync(failure.Message);

            return 1;
        }
    }

    private static async Task<int> UpgradeAsync(string[] arguments)
    {
        var command = MigratorCommand.Parse(arguments);

        var log = new ConsoleUpgradeLog();

        var settings = MigratorSettings.FromEnvironment();

        await using var dataSource = MigratorDataSource.Open(settings);
        await using var maintenanceDataSource = MigratorDataSource.Open(settings.ForMaintenanceDatabase());

        var failure = await new SchemaUpgrade(dataSource, maintenanceDataSource, log)
            .RunAsync(command, CancellationToken.None);

        if (failure is null)
        {
            return 0;
        }

        await Console.Error.WriteLineAsync(
            $"The upgrade failed on '{failure.ErrorScript?.Name}'.");

        return 1;
    }
}
