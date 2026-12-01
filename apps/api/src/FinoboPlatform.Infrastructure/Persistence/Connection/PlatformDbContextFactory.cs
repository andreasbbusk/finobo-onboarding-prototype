using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FinoboPlatform.Infrastructure.Persistence.Connection;

/// <summary>
/// Lets <c>dotnet ef</c> construct a <see cref="PlatformDbContext"/>, which a class library
/// has no host to bootstrap from. See <c>docs/api/reference/data-layer.md</c>.
/// </summary>
public sealed class PlatformDbContextFactory : IDesignTimeDbContextFactory<PlatformDbContext>
{
    /// <summary>Environment variable the design-time connection string is read from.</summary>
    internal const string ConnectionStringVariable = "FINOBO_PLATFORM_DB";

    /// <summary>Builds a context from the first argument, or from the environment variable.</summary>
    /// <exception cref="InvalidOperationException">Neither supplies a connection string.</exception>
    public PlatformDbContext CreateDbContext(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var connectionString = args.Length > 0
            ? args[0]
            : Environment.GetEnvironmentVariable(ConnectionStringVariable);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"No design-time connection string. Set {ConnectionStringVariable} or pass one " +
                "after `--`, e.g. `dotnet dotnet-ef dbcontext info -- \"Host=…\"`.");
        }

        var options = new DbContextOptionsBuilder<PlatformDbContext>();
        PlatformConnection.UseNpgsqlSessionMode(options, connectionString);

        return new PlatformDbContext(options.Options);
    }
}
