using System.Diagnostics;
using OpenTelemetry;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>
/// Gives a span that starts its trace in this process the host's own sample rate, which Sentry scales its span counts
/// by, and every span with a local parent the parent's rate. See <c>docs/api/shared/telemetry/sentry/traces.md</c>.
/// </summary>
internal sealed class TraceSampleRateProcessor(double? tracesSampleRate) : BaseProcessor<Activity>
{
    /// <inheritdoc/>
    public override void OnStart(Activity data)
    {
        if (data.ParentSpanId == default)
        {
            data.SetTag(TracingStartup.ClientSampleRateAttribute, tracesSampleRate);
        }
        else if (data.Parent is { } parent)
        {
            // Parent-based sampling kept this span with its parent, which started first and already carries the rate.
            data.SetTag(TracingStartup.ClientSampleRateAttribute, parent.GetTagItem(TracingStartup.ClientSampleRateAttribute));
        }
    }
}
