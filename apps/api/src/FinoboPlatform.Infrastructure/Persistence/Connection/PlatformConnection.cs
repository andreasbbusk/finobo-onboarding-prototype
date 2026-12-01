using Azure.Core;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinoboPlatform.Infrastructure.Persistence.Connection;

/// <summary>
/// The one place this solution decides how it talks to the platform database.
/// See <c>docs/api/reference/data-layer.md</c>.
/// </summary>
public static class PlatformConnection
{
    /// <summary>What the server's connection ceiling leaves each replica. See <c>docs/api/reference/data-layer.md</c>.</summary>
    public const int MaximumPoolSize = 3;

    /// <summary>Zero, so an idle replica holds no slots out of that ceiling.</summary>
    public const int MinimumPoolSize = 0;

    /// <summary>Applies the non-negotiable pool settings, rejecting the two the RLS scope cannot survive.</summary>
    public static string SessionMode(string configuredConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configuredConnectionString);

        // Through the builder: Npgsql throws on the SqlClient spellings `Max Pool Size=` and `Min Pool Size=`.
        var connection = new NpgsqlConnectionStringBuilder(configuredConnectionString);
        PlatformStartupChecks.VerifySessionPooling(connection);

        connection.MaxPoolSize = MaximumPoolSize;
        connection.MinPoolSize = MinimumPoolSize;

        return connection.ConnectionString;
    }

    /// <summary>Whether the configured login has to present an access token in place of a password.</summary>
    public static bool NeedsAccessToken(string configuredConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configuredConnectionString);

        return string.IsNullOrEmpty(
            new NpgsqlConnectionStringBuilder(configuredConnectionString).Password);
    }

    /// <summary>Session mode over a data source that renews an Entra token, always with a verified server.</summary>
    public static NpgsqlDataSource TokenAuthenticated(
        string configuredConnectionString,
        TokenCredential credential)
    {
        // Forced rather than configured: `Require` checks no hostname, so a bearer token would go
        // to whichever server answered the connection.
        var connection = new NpgsqlConnectionStringBuilder(SessionMode(configuredConnectionString))
        {
            SslMode = SslMode.VerifyFull,
        };

        return ManagedIdentityDataSource.Create(connection.ConnectionString, credential);
    }

    /// <summary>Points a context at the platform database in session mode.</summary>
    /// <param name="tokenAuthenticated">Null to open the connection string directly.</param>
    // The only call to UseNpgsql in the solution. A second one would get neither the
    // pool settings above nor the startup assertions.
    internal static void UseNpgsqlSessionMode(
        DbContextOptionsBuilder builder,
        string configuredConnectionString,
        NpgsqlDataSource? tokenAuthenticated = null)
    {
        if (tokenAuthenticated is null)
        {
            builder.UseNpgsql(SessionMode(configuredConnectionString));
            return;
        }

        builder.UseNpgsql(tokenAuthenticated);
    }
}
