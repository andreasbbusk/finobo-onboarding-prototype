using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>A throwaway Postgres carrying the administrator role the schema runner cannot create for itself.</summary>
internal sealed class HarnessStack : HarnessServer
{
    /// <summary>The port Postgres listens on inside the container.</summary>
    private const int PostgresPort = 5432;

    /// <summary>Fixed: the container is throwaway, and a constant reads better in a failing test.</summary>
    private const string Password = "harness";

    /// <summary>The image's own superuser, for the prelude and the one test that needs <c>BYPASSRLS</c>.</summary>
    private const string ContainerSuperuser = "postgres";

    /// <summary>
    /// The runner's login: no superuser and no <c>BYPASSRLS</c>, as on Azure, so a role model
    /// only a superuser could apply fails here rather than in a deployment.
    /// </summary>
    private const string Administrator = "harness_admin";

    /// <summary>The role the application connects as, created by the runner's role bootstrap.</summary>
    private const string ApplicationRole = "finobo_app";

    /// <summary>The role that owns the schema, also created by the runner's role bootstrap.</summary>
    private const string OwnerRole = "finobo_owner";

    /// <summary>An administrator with Azure's attributes, owning the database so it can create the schema.</summary>
    private const string Prelude =
        $"""
        create role {Administrator} login password '{Password}' nosuperuser createdb createrole;
        alter database postgres owner to {Administrator};
        """;

    private readonly IContainer _database;

    private HarnessStack(IContainer database) => _database = database;

    /// <inheritdoc/>
    internal override string AdministratorConnectionString => ConnectionString(Administrator);

    /// <summary>Connects as the image's superuser, which holds <c>BYPASSRLS</c>.</summary>
    internal string SuperuserConnectionString => ConnectionString(ContainerSuperuser);

    /// <summary>
    /// Connects as <c>finobo_app</c>, which is NOINHERIT with no privileges of its own, so nothing
    /// succeeds that a <c>set local role</c> has not asked for.
    /// </summary>
    internal override string ApplicationConnectionString => ConnectionString(ApplicationRole);

    /// <summary>Connects as <c>finobo_owner</c>, which the product never does, to test what an owner sees.</summary>
    internal override string SchemaOwnerConnectionString => ConnectionString(OwnerRole);

    /// <inheritdoc/>
    internal override string Description => $"a Testcontainers {HarnessImages.Postgres}, password logins";

    /// <inheritdoc/>
    internal override string AdministratorLogin => Administrator;

    /// <inheritdoc/>
    internal override string ApplicationLogin => ApplicationRole;

    /// <summary>Builds the container, without starting it.</summary>
    internal static HarnessStack CreateContainer() => new(BuildDatabase());

    /// <summary>Raises Postgres, then applies the prelude as its superuser.</summary>
    internal override async Task StartAsync(CancellationToken cancellationToken)
    {
        await _database.StartAsync(cancellationToken);
        await RunAsSuperuserAsync(Prelude, cancellationToken);
    }

    /// <summary>
    /// Sets the passwords the schema leaves unset, and gives <c>finobo_owner</c> the
    /// <c>login</c> the product never does, so a test can connect as it.
    /// </summary>
    internal override Task PrepareLoginsAsync(CancellationToken cancellationToken) =>
        RunAsAdministratorAsync(
            $"""
            alter role {ApplicationRole} with password '{Password}';
            alter role {OwnerRole} with login password '{Password}';
            """,
            cancellationToken);

    /// <inheritdoc/>
    internal override IServiceCollection AddApplicationPersistence(
        IServiceCollection services,
        ScopeTripwire tripwire) =>
        services.AddPlatformPersistence(ApplicationConnectionString, tripwire);

    /// <inheritdoc/>
    public override ValueTask DisposeAsync() => _database.DisposeAsync();

    private static IContainer BuildDatabase() =>
        new ContainerBuilder(HarnessImages.Postgres)
            .WithEnvironment("POSTGRES_PASSWORD", Password)
            .WithPortBinding(PostgresPort, assignRandomHostPort: true)
            // pg_isready over TCP: during initdb the temporary server listens on the unix socket only, so
            // a socket probe reports ready too early.
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilCommandIsCompleted("pg_isready", "-h", "127.0.0.1", "-p", "5432"))
            .Build();

    private Task RunAsSuperuserAsync(string sql, CancellationToken cancellationToken) =>
        RunAsync(SuperuserConnectionString, sql, cancellationToken);

    private Task RunAsAdministratorAsync(string sql, CancellationToken cancellationToken) =>
        RunAsync(AdministratorConnectionString, sql, cancellationToken);

    private static async Task RunAsync(
        string connectionString,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private string ConnectionString(string user) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = _database.Hostname,
            Port = _database.GetMappedPublicPort(PostgresPort),
            Database = "postgres",
            Username = user,
            Password = Password,
        }.ConnectionString;
}
