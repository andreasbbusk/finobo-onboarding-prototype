using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>Registers the cron-monitor port.</summary>
public static class CronMonitoringStartup
{
    /// <summary>Wires <see cref="ICronMonitor"/> onto the hub the Sentry SDK registered.</summary>
    public static IServiceCollection AddPlatformCronMonitoring(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // A factory, so ValidateOnBuild does not demand the SDK's IHub on a host without UseSentry (see
        // docs/api/reference/cross-cutting.md).
        services.TryAddSingleton<ICronMonitor>(provider => new SentryCronMonitor(
            provider.GetRequiredService<IHub>(),
            provider.GetRequiredService<IHostEnvironment>()));

        return services;
    }
}
