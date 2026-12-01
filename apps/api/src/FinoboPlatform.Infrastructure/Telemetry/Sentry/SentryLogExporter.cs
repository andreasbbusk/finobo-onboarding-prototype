using System.Reflection;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>
/// Sends log records to Sentry's OTLP endpoint, scrubbed on the batch export thread. See
/// <c>docs/api/shared/telemetry/sentry/logs.md</c>.
/// </summary>
internal sealed class SentryLogExporter : BaseExporter<LogRecord>
{
    private readonly OtlpLogExporter _otlp;
    private readonly string? _environment;
    private readonly string? _release;

    // Both internal to the SDK, and resolved as the host builds, so an SDK without them stops the host, not the export thread.
    // Copy is how the SDK keeps a record past its pool slot; the parent is where the sealed OTLP exporter reads its resource.
    private readonly Func<LogRecord, LogRecord> _copy =
        SdkMember<Func<LogRecord, LogRecord>>(typeof(LogRecord).GetMethod("Copy", BindingFlags.Instance | BindingFlags.NonPublic));

    private readonly Action<BaseExporter<LogRecord>, BaseProvider?> _setParentProvider =
        SdkMember<Action<BaseExporter<LogRecord>, BaseProvider?>>(
            typeof(BaseExporter<LogRecord>).GetProperty(nameof(ParentProvider))?.GetSetMethod(nonPublic: true));

    /// <summary>An exporter to the project the DSN in <paramref name="options"/> names, on OTLP options of its own.</summary>
    /// <param name="httpClientFactory">Builds the client the exports are sent with.</param>
    internal SentryLogExporter(SentryOptions options, Func<HttpClient> httpClientFactory)
    {
        _otlp = new OtlpLogExporter(SentryOtlpEndpoint.Options(options, httpClientFactory, "logs"));
        _environment = options.Environment;
        _release = options.Release;
    }

    /// <inheritdoc/>
    public override ExportResult Export(in Batch<LogRecord> batch)
    {
        // The batch hands a pooled record back for reuse once it moves past it, so copies are what go on.
        var records = new List<LogRecord>();
        foreach (var record in batch)
        {
            if (TryScrubbedCopy(record) is { } copy)
            {
                records.Add(copy);
            }
        }

        return records.Count == 0 ? ExportResult.Success : ExportScrubbed(records);
    }

    // The OTLP exporter releases its client on shutdown; disposing it does nothing more.
    /// <inheritdoc/>
    protected override bool OnShutdown(int timeoutMilliseconds) => _otlp.Shutdown(timeoutMilliseconds);

    private ExportResult ExportScrubbed(List<LogRecord> records)
    {
        // The SDK sets a parent, and with it the resource that names the service, only on this wrapper.
        if (_otlp.ParentProvider is null)
        {
            _setParentProvider(_otlp, ParentProvider);
        }

        return _otlp.Export(new Batch<LogRecord>([.. records], records.Count));
    }

    private LogRecord? TryScrubbedCopy(LogRecord record)
    {
        try
        {
            var copy = _copy(record);
            SentryLogScrubber.Scrub(copy);
            copy.Attributes =
            [
                .. copy.Attributes ?? [],
                new(SentryOtlpEndpoint.EnvironmentAttribute, _environment),
                new(SentryOtlpEndpoint.ReleaseAttribute, _release),
            ];
            return copy;
        }
#pragma warning disable CA1031 // Fail closed: dropping the line beats shipping an unredacted one.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private static T SdkMember<T>(MethodInfo? member)
        where T : Delegate =>
        member?.CreateDelegate<T>() ?? throw new InvalidOperationException($"OpenTelemetry has no member that fits {typeof(T)}.");
}
