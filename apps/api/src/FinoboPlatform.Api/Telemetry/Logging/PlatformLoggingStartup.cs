namespace FinoboPlatform.Api.Telemetry.Logging;

/// <summary>
/// Application logging: JSON on stdout, which is what Container Apps ingests into Log
/// Analytics. See <c>docs/api/shared/telemetry/logging.md</c>.
/// </summary>
public static class PlatformLoggingStartup
{
    /// <summary>Replaces the default providers with a JSON console at the environment's level.</summary>
    public static void AddPlatformLogging(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole(console =>
        {
            console.IncludeScopes = true;
            console.UseUtcTimestamp = true;
            console.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";
        });

        // The host default adds ParentId, which is all zeros on a request that arrives without traceparent.
        builder.Logging.Configure(options =>
            options.ActivityTrackingOptions = ActivityTrackingOptions.SpanId | ActivityTrackingOptions.TraceId);

        // AddFilter, not SetMinimumLevel: WebApplicationBuilder seeds a catch-all Information rule, and a
        // matching rule beats the minimum level.
        var minimum = MinimumLevel(builder.Environment);
        builder.Logging.AddFilter(level => level >= minimum);
    }

    private static LogLevel MinimumLevel(IHostEnvironment environment) =>
        environment.IsEnvironment(PlatformEnvironments.Test) ? LogLevel.None : LogLevel.Information;
}
