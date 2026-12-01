using FinoboPlatform.Api.Http;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.Api.Telemetry;

/// <summary>Reads the browser's PostHog ids off the request, once, for every service that captures for the browser.</summary>
public static class RequestAnalyticsStartup
{
    /// <summary>Registers the request's <see cref="RequestAnalyticsService"/>. TryAdd, so a second module adds no second descriptor.</summary>
    public static IServiceCollection AddRequestAnalytics(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();

        // A scope outside a request, such as a background job's, has no ids and so captures nothing.
        services.TryAddScoped(scope =>
        {
            var request = scope.GetRequiredService<IHttpContextAccessor>().HttpContext?.Request;
            return new RequestAnalyticsService(
                scope.GetRequiredService<IAnalyticsClient>(),
                AnalyticsId(request, PlatformHeaders.PosthogDistinctId),
                AnalyticsId(request, PlatformHeaders.PosthogSessionId));
        });

        return services;
    }

    // Analytics never fails a request, so an id that is not one plain value within the cap is dropped, not refused.
    private static string? AnalyticsId(HttpRequest? request, string header) =>
        request?.Headers[header] is { Count: 1 } values
            && values[0] is { Length: > 0 and <= LeadFieldLengths.AnalyticsId } id
            ? id
            : null;
}
