using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>Registers the issue-reporting port.</summary>
public static class IssueReportingStartup
{
    /// <summary>Wires <see cref="IIssueReporter"/> onto the hub the Sentry SDK registered.</summary>
    public static IServiceCollection AddPlatformIssueReporting(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // A factory, so ValidateOnBuild does not demand the SDK's IHub on a host without UseSentry (see
        // docs/api/reference/cross-cutting.md). TryAdd, so a second module adds no second descriptor.
        services.TryAddScoped<IIssueReporter>(
            scope => new SentryIssueReporter(scope.GetRequiredService<IHub>()));

        return services;
    }
}
