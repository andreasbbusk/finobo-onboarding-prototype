using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.Infrastructure.Http;

/// <summary>Keeps a client's request URLs out of logs and Sentry's breadcrumbs. See <c>docs/api/shared/telemetry/sentry/pii-scrubber.md</c>.</summary>
internal static class HttpClientTelemetry
{
    /// <summary>
    /// Removes the factory's loggers and Sentry's handler, which records the whole URL as an <c>http</c> breadcrumb;
    /// for a client whose paths carry an address or a contact id, which no rule recognises.
    /// </summary>
    internal static IHttpClientBuilder KeepUrlsOutOfTelemetry(this IHttpClientBuilder builder) =>
        builder
            .RemoveAllLoggers()
            .ConfigureAdditionalHttpMessageHandlers(static (handlers, _) => WithoutSentry(handlers));

    private static void WithoutSentry(IList<DelegatingHandler> handlers)
    {
        foreach (var sentry in handlers.OfType<SentryHttpMessageHandler>().ToList())
        {
            handlers.Remove(sentry);
        }
    }
}
