using DbUp;
using DbUp.Builder;
using DbUp.Engine;
using DbUp.Engine.Output;
using DbUp.Helpers;
using DbUp.Postgresql;
using Npgsql;

namespace FinoboPlatform.Migrator;

/// <summary>
/// Applies the schema phase by phase. Each phase is its own upgrade because they differ in role
/// and journal, and a preprocessor cannot tell one script from another.
/// </summary>
/// <param name="maintenanceDataSource">The same server's <c>postgres</c> database, where Azure registers logins.</param>
internal sealed class SchemaUpgrade(
    NpgsqlDataSource dataSource,
    NpgsqlDataSource maintenanceDataSource,
    IUpgradeLog log)
{
    /// <summary>Applies everything the command asked for.</summary>
    /// <returns>The phase that failed, or null when every phase succeeded.</returns>
    internal async Task<DatabaseUpgradeResult?> RunAsync(
        MigratorCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await MigrationJournal.EnsureSchemaAsync(dataSource, cancellationToken);

        // Before anything is applied, so what it reports is the state this run arrived to
        // rather than one its own schema phase produced.
        await HardeningDrift.ReportAsync(dataSource, log, cancellationToken);

        foreach (var phase in PhasesFor(command))
        {
            var result = phase.PerformUpgrade();

            if (!result.Successful)
            {
                return result;
            }
        }

        // After the phases: on a fresh cluster the granted roles do not exist before the
        // bootstrap, and the grant answers 42704.
        if (command.RuntimePrincipal is { } principal)
        {
            await RuntimePrincipal.GrantAsync(maintenanceDataSource, principal, cancellationToken);
        }

        return null;
    }

    private IEnumerable<UpgradeEngine> PhasesFor(MigratorCommand command)
    {
        yield return Bootstrap();
        yield return Schema();
        yield return Hardening();

        if (command.SeedDevelopmentData)
        {
            yield return Seed();
        }

        yield return Invariant();
    }

    private UpgradeEngine Bootstrap() =>
        Journalled(SchemaScripts.Bootstrap, runGroup: 0).Build();

    private UpgradeEngine Schema() =>
        Journalled(SchemaScripts.Schema, runGroup: 1)
            .WithPreprocessor(new AssumedRolePreprocessor(SchemaScripts.OwnerRole))
            .Build();

    // Unjournalled, so every run hardens whatever a later schema script added.
    private UpgradeEngine Hardening() =>
        Unjournalled(SchemaScripts.Hardening, runGroup: 2)
            .WithPreprocessor(new AssumedRolePreprocessor(SchemaScripts.OwnerRole))
            .Build();

    private UpgradeEngine Seed() =>
        Journalled(SchemaScripts.Seed, runGroup: 3)
            .WithPreprocessor(new AssumedRolePreprocessor(SchemaScripts.SeedRole))
            .Build();

    // Unjournalled: a post-condition must run even when nothing was left to apply.
    private UpgradeEngine Invariant() =>
        Unjournalled(SchemaScripts.Invariant, runGroup: 4).Build();

    private UpgradeEngineBuilder Unjournalled(Func<string, bool> scripts, int runGroup) =>
        Phase(scripts, runGroup).JournalTo(new NullJournal());

    private UpgradeEngineBuilder Journalled(Func<string, bool> scripts, int runGroup) =>
        Phase(scripts, runGroup)
            .JournalToPostgresqlTable(MigrationJournal.Schema, MigrationJournal.Table);

    private UpgradeEngineBuilder Phase(Func<string, bool> scripts, int runGroup) =>
        DeployChanges.To
            .PostgresqlDatabase(new PostgresqlConnectionManager(dataSource))
            .WithScriptsEmbeddedInAssembly(
                SchemaScripts.Source,
                scripts,
                new SqlScriptOptions { RunGroupOrder = runGroup })
            // DbUp would otherwise consume named dollar quotes ($body$, $uid$) as variables.
            .WithVariablesDisabled()
            .WithTransactionPerScript()
            .LogTo(log);
}
