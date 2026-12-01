namespace FinoboPlatform.Api.Telemetry.Logging;

/// <summary>Mounts the request log.</summary>
public static class PlatformRequestLoggingStartup
{
    /// <summary>Logs a request as it arrives and as it completes; a passing <c>/health</c> check is skipped.</summary>
    public static void UsePlatformRequestLogging(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseMiddleware<RequestLoggingMiddleware>();
    }
}
