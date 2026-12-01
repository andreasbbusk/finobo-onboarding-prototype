using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.TrustedProxy;
using OpenTelemetry.Context.Propagation;
using Sentry.OpenTelemetry;

namespace FinoboPlatform.Api.Telemetry.Sentry;

/// <summary>
/// Continues the trace a request's <c>sentry-trace</c> and <c>baggage</c> announce only when the request presents
/// the proxy secret. See <c>docs/api/shared/telemetry/sentry/traces.md</c>.
/// </summary>
/// <param name="proxySecret">The configured proxy secret; unset continues no trace.</param>
internal sealed class WebTracePropagator(string? proxySecret) : TextMapPropagator
{
    private readonly SentryPropagator _sentry = new();

    /// <inheritdoc/>
    public override ISet<string> Fields => _sentry.Fields;

    /// <inheritdoc/>
    public override PropagationContext Extract<T>(
        PropagationContext context,
        T carrier,
        Func<T, string, IEnumerable<string>?> getter) =>
        ProxySecret.IsPresented(proxySecret, getter(carrier, PlatformHeaders.ProxySecret))
            ? _sentry.Extract(context, carrier, getter)
            : context;

    /// <summary>Injects nothing, so no outgoing call carries the web's trace to a third party.</summary>
    public override void Inject<T>(PropagationContext context, T carrier, Action<T, string, string> setter)
    {
    }
}
