namespace FinoboPlatform.EntraMailRouter.Telemetry;

/// <summary>JSON on stdout, which Container Apps ingests into Log Analytics.</summary>
internal static class EntraMailRouterLoggingStartup
{
    /// <summary>Replaces the default providers with a JSON console and sets the framework's levels.</summary>
    internal static void AddEntraMailRouterLogging(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole(console =>
        {
            console.IncludeScopes = true;
            console.UseUtcTimestamp = true;
            console.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";
        });

        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);

        // Nothing here protects data with Data Protection; its warnings are only the key ring's warm-up at start.
        builder.Logging.AddFilter("Microsoft.AspNetCore.DataProtection", LogLevel.Error);

        // A refused callout shows in the tenant only as an error code; these lines say which check refused it.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Authentication", LogLevel.Information);
        builder.Logging.AddFilter("Microsoft.AspNetCore.Authorization", LogLevel.Information);
    }
}
