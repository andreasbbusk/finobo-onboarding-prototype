using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using PostHog.Config;

namespace FinoboPlatform.Infrastructure.Telemetry.PostHog;

/// <summary>Registers the analytics port and the client behind it.</summary>
public static class PostHogAnalyticsStartup
{
    /// <summary>Wires PostHog where a project token is set, and the soft-disabled client where not.</summary>
    public static IServiceCollection AddPlatformAnalytics(
        this IServiceCollection services,
        AnalyticsOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.ProjectToken))
        {
            return services.AddSingleton<IAnalyticsClient, NullAnalyticsClient>();
        }

        services.AddSingleton(options);
        services.AddPostHog(posthog => posthog.PostConfigure(configured =>
        {
            configured.ProjectToken = options.ProjectToken;
            configured.HostUrl = new Uri(options.Host, UriKind.Absolute);

            // One event per flush: batching would lose a funnel's tail when a replica recycles, the volume is a
            // few events per onboarding, and no flush timer is left waiting.
            configured.FlushAt = 1;
        }));

        return services.AddSingleton<IAnalyticsClient, PostHogAnalyticsClient>();
    }
}
