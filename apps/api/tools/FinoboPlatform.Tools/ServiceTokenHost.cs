using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.Infrastructure.Persistence.ServiceTokens;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.Tools;

/// <summary>The CLI's container: persistence, and the administration service over it.</summary>
internal static class ServiceTokenHost
{
    private const string ConnectionStringVariable = "ConnectionStrings__Platform";

    private const string DesignTimeVariable = "FINOBO_PLATFORM_DB";

    /// <summary>
    /// Builds the container, taking the database from <c>ConnectionStrings__Platform</c>
    /// or <c>FINOBO_PLATFORM_DB</c> — check which one is set before revoking anything.
    /// </summary>
    /// <exception cref="ServiceTokenUsageException">Neither variable is set.</exception>
    internal static ServiceProvider Build() =>
        new ServiceCollection()
            // Armed, where the API arms it only in Development: a CLI has no request to lose, so a forgotten
            // scope fails loudly rather than as a bare 42501.
            .AddPlatformPersistence(ConnectionString(), ScopeTripwire.Armed)
            // The only host that binds the administration store, which is what keeps a
            // mint off the API's attack surface.
            .AddServiceTokenAdministration()
            .BuildServiceProvider();

    private static string ConnectionString() =>
        Environment.GetEnvironmentVariable(ConnectionStringVariable)
        ?? Environment.GetEnvironmentVariable(DesignTimeVariable)
        ?? throw new ServiceTokenUsageException(
            $"No platform connection string. Set {ConnectionStringVariable} or {DesignTimeVariable}.");
}
