using System.Diagnostics;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>
/// Stops ASP.NET Core parenting a request on its <c>traceparent</c>, so the host's text map propagator alone
/// decides whether a request continues a trace.
/// </summary>
internal sealed class NoIncomingTraceContext : DistributedContextPropagator
{
    /// <inheritdoc/>
    public override IReadOnlyCollection<string> Fields { get; } = [];

    /// <inheritdoc/>
    public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter)
    {
    }

    /// <inheritdoc/>
    public override void ExtractTraceIdAndState(
        object? carrier,
        PropagatorGetterCallback? getter,
        out string? traceId,
        out string? traceState)
    {
        traceId = null;
        traceState = null;
    }

    /// <inheritdoc/>
    public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(object? carrier, PropagatorGetterCallback? getter) => null;
}
