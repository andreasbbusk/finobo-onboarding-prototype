using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>The server a run migrates and logs in against: a container, or the one <see cref="HarnessTarget.ServerVariable"/> names.</summary>
internal abstract class HarnessServer : IAsyncDisposable
{
    /// <summary>Connects as the administrator the schema runner runs as, a member of <c>finobo_owner</c>.</summary>
    internal abstract string AdministratorConnectionString { get; }

    /// <summary>Connects as the application login, which holds no privileges of its own.</summary>
    internal abstract string ApplicationConnectionString { get; }

    /// <summary>Connects with <c>finobo_owner</c> as <c>current_user</c>, which the product never does.</summary>
    internal abstract string SchemaOwnerConnectionString { get; }

    /// <summary>The role name <c>session_user</c> reports on an administrator connection.</summary>
    internal abstract string AdministratorLogin { get; }

    /// <summary>The role name <c>session_user</c> reports on an application connection.</summary>
    internal abstract string ApplicationLogin { get; }

    /// <summary>One line naming the server and how the run authenticates to it, printed at fixture start.</summary>
    internal abstract string Description { get; }

    /// <summary>The container, or the external server the environment names.</summary>
    /// <exception cref="InvalidOperationException">The external server is misconfigured.</exception>
    internal static HarnessServer Create() =>
        HarnessTarget.Settings is { } settings
            ? new ExternalServer(settings)
            : HarnessStack.CreateContainer();

    /// <summary>Makes an empty database the administrator owns, ready for the schema runner.</summary>
    internal abstract Task StartAsync(CancellationToken cancellationToken);

    /// <summary>Makes the application and owner logins usable, once the schema has created their roles.</summary>
    internal abstract Task PrepareLoginsAsync(CancellationToken cancellationToken);

    /// <summary>Registers persistence over the application login, the way the host itself would.</summary>
    internal abstract IServiceCollection AddApplicationPersistence(
        IServiceCollection services,
        ScopeTripwire tripwire);

    /// <inheritdoc/>
    public abstract ValueTask DisposeAsync();
}
