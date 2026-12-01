using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>A server this run does not own, where it creates, migrates and drops its own database.</summary>
// The runner rewrites shared role rows, so the image must come from the deployed migrator's
// commit and never run beside a migrator job. See docs/api/reference/integration-harness.md.
internal sealed class ExternalServer(ExternalServerSettings settings) : HarnessServer
{
    /// <summary>The database every server has, which the administrator creates and drops from.</summary>
    private const string MaintenanceDatabase = "postgres";

    /// <summary>A startup option, not a login: <c>finobo_owner</c> has no <c>LOGIN</c>, and <c>DISCARD ALL</c> resets back to it.</summary>
    private const string AssumeOwnerOption = "-c role=finobo_owner";

    private readonly string _database = HarnessDatabaseName.New();

    private bool _created;

    /// <inheritdoc/>
    internal override string AdministratorConnectionString =>
        WithToken(settings.Administrator, OwnedDatabase);

    /// <inheritdoc/>
    internal override string ApplicationConnectionString =>
        WithToken(settings.Application, OwnedDatabase);

    /// <inheritdoc/>
    internal override string SchemaOwnerConnectionString =>
        new NpgsqlConnectionStringBuilder(AdministratorConnectionString)
        {
            Options = AssumeOwnerOption,
        }.ConnectionString;

    /// <inheritdoc/>
    internal override string AdministratorLogin => settings.Administrator.Principal;

    /// <inheritdoc/>
    internal override string ApplicationLogin => settings.Application.Principal;

    private string OwnedDatabase => HarnessDatabaseName.EnsureOwned(_database);

    /// <inheritdoc/>
    internal override async Task StartAsync(CancellationToken cancellationToken)
    {
        await ExecuteOnServerAsync($"create database {OwnedDatabase}", cancellationToken);
        _created = true;
    }

    /// <inheritdoc/>
    internal override string Description => settings.Description;

    /// <inheritdoc/>
    // Nothing to do: both identities were registered by the deployment's own schema run, and
    // roles are cluster-wide, so a password or a LOGIN granted here would outlive this run.
    internal override Task PrepareLoginsAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    // Through the production token path, so a run longer than one token's life renews it. A
    // rehearsal logs in by password: the token path forces VerifyFull, which a loopback server cannot meet.
    internal override IServiceCollection AddApplicationPersistence(
        IServiceCollection services,
        ScopeTripwire tripwire) =>
        settings.SslMode is SslMode.VerifyFull
            ? services.AddPlatformPersistence(
                Passwordless(settings.Application, OwnedDatabase),
                tripwire,
                settings.Application.Credential)
            : services.AddPlatformPersistence(ApplicationConnectionString, tripwire);

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
        if (!_created)
        {
            return;
        }

        // A database with an open connection cannot be dropped, and every pool is this run's.
        NpgsqlConnection.ClearAllPools();

        await ExecuteOnServerAsync(
            $"drop database if exists {OwnedDatabase} with (force)",
            CancellationToken.None);
    }

    private async Task ExecuteOnServerAsync(string sql, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(
            WithToken(settings.Administrator, MaintenanceDatabase));
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Read on every use rather than once: the credential caches its token and renews it
    // ahead of expiry, so a connection string taken late in a run still logs in.
    private string WithToken(ExternalLogin login, string database) =>
        new NpgsqlConnectionStringBuilder(Passwordless(login, database))
        {
            Password = login.Credential
                .GetToken(EntraDatabaseToken.RequestContext, CancellationToken.None)
                .Token,
        }.ConnectionString;

    private string Passwordless(ExternalLogin login, string database) =>
        new NpgsqlConnectionStringBuilder(
            ManagedIdentityDataSource.ConnectionString(settings.Host, database, login.Principal))
        {
            SslMode = settings.SslMode,
        }.ConnectionString;
}
