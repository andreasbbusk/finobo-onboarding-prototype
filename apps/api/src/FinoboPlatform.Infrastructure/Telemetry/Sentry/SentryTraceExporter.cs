using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Exporter;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>
/// Sends spans to Sentry's OTLP endpoint, scrubbed on the batch export thread. See
/// <c>docs/api/shared/telemetry/sentry/traces.md</c>.
/// </summary>
public sealed class SentryTraceExporter : OtlpTraceExporter
{
    private readonly string? _environment;
    private readonly string? _release;

    /// <summary>An exporter to the project the DSN in <paramref name="options"/> names, on OTLP options of its own.</summary>
    /// <param name="httpClientFactory">Builds the client the exports are sent with.</param>
    public SentryTraceExporter(SentryOptions options, Func<HttpClient> httpClientFactory)
        : base(NewOptionsForSentry(options, httpClientFactory))
    {
        _environment = options.Environment;
        _release = options.Release;
    }

    /// <inheritdoc/>
    public override ExportResult Export(in Batch<Activity> activityBatch)
    {
        // A batch can be read once, so the spans that survive go on in a new one.
        var spans = new List<Activity>();
        foreach (var span in activityBatch)
        {
            if (TryScrub(span))
            {
                span.SetTag(SentryOtlpEndpoint.EnvironmentAttribute, _environment);
                span.SetTag(SentryOtlpEndpoint.ReleaseAttribute, _release);
                spans.Add(span);
            }
        }

        return spans.Count == 0 ? ExportResult.Success : base.Export(new Batch<Activity>([.. spans], spans.Count));
    }

    private static bool TryScrub(Activity span)
    {
        try
        {
            SentrySpanScrubber.Scrub(span);
            return true;
        }
#pragma warning disable CA1031 // Fail closed: dropping the span beats shipping an unredacted one.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    private static OtlpExporterOptions NewOptionsForSentry(SentryOptions options, Func<HttpClient> httpClientFactory)
    {
        ZeroSpanEventAndLinkLimitsForTheProcess();
        return SentryOtlpEndpoint.Options(options, httpClientFactory, "traces");
    }

    // The base constructor reads these limits only from the environment. Events and links carry attributes the
    // scrubber cannot rewrite, an exception's message among them, so none may leave.
    private static void ZeroSpanEventAndLinkLimitsForTheProcess()
    {
        Environment.SetEnvironmentVariable("OTEL_SPAN_EVENT_COUNT_LIMIT", "0");
        Environment.SetEnvironmentVariable("OTEL_SPAN_LINK_COUNT_LIMIT", "0");
    }
}
