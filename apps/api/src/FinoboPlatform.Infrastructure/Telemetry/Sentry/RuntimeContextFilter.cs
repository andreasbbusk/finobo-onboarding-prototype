using Sentry.Extensibility;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>
/// Removes the runtime snapshots the SDK attaches to every error event. See
/// <c>docs/api/shared/telemetry/sentry/pii-scrubber.md</c>.
/// </summary>
internal sealed class RuntimeContextFilter : ISentryEventProcessor
{
    /// <summary>The context names removed from every event.</summary>
    internal static IReadOnlyList<string> DroppedContexts { get; } =
        ["Memory Info", "ThreadPool Info", "Dynamic Code", "Current Culture"];

    /// <inheritdoc/>
    public SentryEvent? Process(SentryEvent @event)
    {
        ArgumentNullException.ThrowIfNull(@event);

        foreach (var name in DroppedContexts)
        {
            @event.Contexts.Remove(name);
        }

        return @event;
    }
}
