using System.Diagnostics;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.Infrastructure.Persistence.ServiceTokens;
using FinoboPlatform.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>The migrated database <see cref="PlatformDatabaseSuite"/> shares. See <c>docs/api/reference/integration-harness.md</c>.</summary>
// Everything connects as the application login and enters a role through PlatformScope; the
// default provider's tripwire is disarmed so a test can observe the database's own 42501.
public sealed class PlatformDatabaseFixture : IAsyncLifetime
{
    private HarnessServer? _server;
    private ServiceProvider? _application;
    private ServiceProvider? _armed;

    /// <summary>How long raising the server and migrating took, which <see cref="PlatformHarnessTests"/> reports.</summary>
    public TimeSpan StartupDuration { get; private set; }

    /// <inheritdoc cref="HarnessServer.SchemaOwnerConnectionString"/>
    internal string SchemaOwnerConnectionString => Server.SchemaOwnerConnectionString;

    /// <inheritdoc cref="HarnessServer.AdministratorConnectionString"/>
    internal string AdministratorConnectionString => Server.AdministratorConnectionString;

    /// <inheritdoc cref="HarnessStack.SuperuserConnectionString"/>
    /// <exception cref="InvalidOperationException">The run targets an external server, which grants no superuser.</exception>
    internal string SuperuserConnectionString =>
        (Server as HarnessStack)?.SuperuserConnectionString
        ?? throw new InvalidOperationException("Only the container harness has a superuser.");

    /// <inheritdoc cref="HarnessServer.ApplicationConnectionString"/>
    internal string ApplicationConnectionString => Server.ApplicationConnectionString;

    /// <inheritdoc cref="HarnessServer.AdministratorLogin"/>
    internal string AdministratorLogin => Server.AdministratorLogin;

    /// <inheritdoc cref="HarnessServer.ApplicationLogin"/>
    internal string ApplicationLogin => Server.ApplicationLogin;

    private HarnessServer Server =>
        _server ?? throw new InvalidOperationException("The harness has not started.");

    /// <summary>
    /// A person row with an account attached, through the production seam. The account id is
    /// invented, since <c>platform.person.auth_user_id</c> carries no foreign key.
    /// </summary>
    internal async Task<PlatformPerson> NewPersonAsync(CancellationToken cancellationToken)
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var authUserId = Guid.NewGuid();

        var personId = await ProvisionAsync(
                new ProvisionedIdentity(authUserId, new PersonContact(email, Phone: null)),
                cancellationToken);

        return new PlatformPerson(authUserId, personId) { Email = email };
    }

    /// <summary>A person row with no account attached, as for a customer created by another customer.</summary>
    internal Task<Guid> NewUnlinkedPersonAsync(CancellationToken cancellationToken) =>
        this.QueryAsServiceRole(async services =>
        {
            var row = new Person { Email = $"{Guid.NewGuid():N}@example.com" };
            services.Context().People.Add(row);
            await services.Context().SaveChangesAsync(cancellationToken);

            return row.Id;
        });

    /// <summary>Provisions the person row for an account, through the production seam.</summary>
    internal Task<Guid> ProvisionAsync(ProvisionedIdentity identity, CancellationToken cancellationToken) =>
        InScopeAsync(people => people.ProvisionAsync(identity, cancellationToken));

    /// <summary>Attaches an account to a person row that has none, under the email the row holds now.</summary>
    internal async Task LinkAsync(Guid personId, Guid authUserId, CancellationToken cancellationToken)
    {
        var email = await this.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.Email)
            .SingleOrDefaultAsync(cancellationToken));

        await LinkAsync(personId, authUserId, email ?? string.Empty, cancellationToken);
    }

    /// <summary>Attaches an account to a person row that has none, through the production seam.</summary>
    internal Task LinkAsync(Guid personId, Guid authUserId, string email, CancellationToken cancellationToken) =>
        InScopeAsync(async people =>
        {
            await people.LinkAsync(personId, authUserId, email, cancellationToken);

            return true;
        });

    /// <summary>Detaches an account from its person row, through the production seam.</summary>
    internal Task UnlinkAsync(Guid authUserId, CancellationToken cancellationToken) =>
        InScopeAsync(async people =>
        {
            await people.UnlinkAsync(authUserId, cancellationToken);

            return true;
        });

    /// <summary>Stamps both contact columns, which no production seam updates together.</summary>
    internal Task StampContactAsync(
        Guid personId,
        string? email,
        string? phone,
        CancellationToken cancellationToken) =>
        this.QueryAsServiceRole(services => services.Context().Database.ExecuteSqlAsync(
            $"update platform.person set email = {email}, phone = {phone} where id = {personId}",
            cancellationToken));

    /// <summary>Stamps the person's confirmed phone.</summary>
    internal Task ConfirmPhoneAsync(Guid personId, CancellationToken cancellationToken) =>
        this.QueryAsServiceRole(services => services.Context().Database.ExecuteSqlAsync(
            $"update platform.person set phone_confirmed_at = now() where id = {personId}",
            cancellationToken));

    /// <summary>
    /// Closes the onboarding write window. It moves an existing subject across the gate rather
    /// than making a second one, so a test of both halves has one difference between them.
    /// </summary>
    internal Task CompleteOnboardingAsync(Guid personId, CancellationToken cancellationToken) =>
        this.QueryAsServiceRole(services => services.Context().Database.ExecuteSqlAsync(
            $"update platform.person set onboarding_completed_at = now() where id = {personId}",
            cancellationToken));

    /// <summary>Runs <paramref name="statement"/> as the administrator in <c>finobo_definer</c>, the role the docs name for editing a backend-only table by hand.</summary>
    // None, so a cleanup a test runs in its finally always runs.
    internal async Task AsDefinerAsync(string statement)
    {
        await using var connection = new NpgsqlConnection(AdministratorConnectionString);
        await connection.OpenAsync(CancellationToken.None);

        await using var command = connection.CreateCommand();
        command.CommandText = $"set role finobo_definer; {statement}";
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var startup = Stopwatch.StartNew();

        _server = HarnessServer.Create();

        // Printed rather than logged: the job reads the runner's output, and a rehearsal's
        // weaker TLS should be visible there rather than inferred.
        Console.WriteLine($"Integration harness: {_server.Description}");

        // No catch-and-dispose: xunit.v3 4.0.0 disposes a collection fixture whose InitializeAsync
        // threw, and that drops a half-built run's database.
        await _server.StartAsync(cancellationToken);
        await PlatformSchema
            .ApplyAsync(_server.AdministratorConnectionString, cancellationToken);

        // Only after the schema: both roles are created by the runner's role bootstrap.
        await _server.PrepareLoginsAsync(cancellationToken);

        StartupDuration = startup.Elapsed;

        _application = BuildProvider(_server, ScopeTripwire.Disarmed);
        _armed = BuildProvider(_server, ScopeTripwire.Armed);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        foreach (var provider in new[] { _application, _armed })
        {
            if (provider is not null)
            {
                await provider.DisposeAsync();
            }
        }

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }
    }

    /// <summary>
    /// A container scope over the application role, tripwire disarmed. Enter an RLS scope
    /// inside it before querying — see <see cref="PlatformDatabaseScopes"/>.
    /// </summary>
    internal AsyncServiceScope Scope() => ScopeOf(_application);

    /// <summary>The same, with <c>RequireScopeInterceptor</c> wired in.</summary>
    internal AsyncServiceScope ArmedScope() => ScopeOf(_armed);

    /// <summary>
    /// A container over the application role, plus the service-token administration store the web
    /// host leaves out (this stands in for the CLI) and logging, which <c>AddDbContext</c> does not wire.
    /// </summary>
    internal static ServiceProvider BuildProvider(string connectionString, ScopeTripwire tripwire) =>
        Compose(services => services.AddPlatformPersistence(connectionString, tripwire));

    /// <summary>The same over the server's own application login, however that login authenticates.</summary>
    private static ServiceProvider BuildProvider(HarnessServer server, ScopeTripwire tripwire) =>
        Compose(services => server.AddApplicationPersistence(services, tripwire));

    private static ServiceProvider Compose(Func<IServiceCollection, IServiceCollection> addPersistence) =>
        addPersistence(new ServiceCollection().AddLogging())
            .AddServiceTokenAdministration()
            .BuildServiceProvider();

    /// <summary>Runs one call against a store resolved in a container scope of its own.</summary>
    internal async Task<T> InScopeAsync<TStore, T>(Func<TStore, Task<T>> work)
        where TStore : notnull
    {
        await using var scope = Scope();

        return await work(scope.ServiceProvider.GetRequiredService<TStore>());
    }

    /// <summary>The same, for a call that returns nothing.</summary>
    internal async Task InScopeAsync<TStore>(Func<TStore, Task> work)
        where TStore : notnull
    {
        await using var scope = Scope();

        await work(scope.ServiceProvider.GetRequiredService<TStore>());
    }

    /// <summary>Runs one call against the account-to-person link, in a container scope of its own.</summary>
    private Task<T> InScopeAsync<T>(Func<IPersonProvisioner, Task<T>> work) =>
        InScopeAsync<IPersonProvisioner, T>(work);

    private static AsyncServiceScope ScopeOf(ServiceProvider? provider) =>
        (provider ?? throw new InvalidOperationException("The harness has not started."))
            .CreateAsyncScope();
}
