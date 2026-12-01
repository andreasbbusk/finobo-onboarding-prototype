using FinoboPlatform.Infrastructure.Telemetry.PostHog;

namespace FinoboPlatform.Api.Telemetry;

/// <summary>Analytics wiring.</summary>
public static class PlatformAnalyticsStartup
{
    /// <summary>
    /// Binds the <c>Analytics</c> section and registers the client — soft-disabled without a token.
    /// </summary>
    public static void AddPlatformAnalytics(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = new AnalyticsOptions();
        builder.Configuration.GetSection(AnalyticsOptions.SectionName).Bind(options);

        // Lower-cased to match the values already in the PostHog dashboards. Set by the host so
        // Infrastructure needs no IHostEnvironment.
        options.Environment = builder.Environment.EnvironmentName.ToLowerInvariant();

        builder.Services.AddPlatformAnalytics(options);
    }
}
