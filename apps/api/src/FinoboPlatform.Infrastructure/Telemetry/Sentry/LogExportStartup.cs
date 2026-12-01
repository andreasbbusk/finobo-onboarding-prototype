using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>Log lines through OpenTelemetry and the scrubbing exporter to Sentry. See <c>docs/api/shared/telemetry/sentry/logs.md</c>.</summary>
public static class LogExportStartup
{
    /// <summary>Exports every line the host's level filters let through <see cref="SentryLogExporter"/> where a DSN is set.</summary>
    /// <typeparam name="TOptions">The host's Sentry options type, read once the SDK has configured it.</typeparam>
    /// <returns>The same builder.</returns>
    public static IOpenTelemetryBuilder AddPlatformLogExport<TOptions>(this IOpenTelemetryBuilder telemetry)
        where TOptions : SentryOptions
    {
        ArgumentNullException.ThrowIfNull(telemetry);

        telemetry.Services.ConfigureOpenTelemetryLoggerProvider((services, logging) =>
            Configure(services, logging, services.GetRequiredService<IOptions<TOptions>>().Value));

        // The exporter cannot rewrite a scope, so none leaves; each record's trace and span id stand in for RequestId.
        return telemetry.WithLogging(configureBuilder: null, configureOptions: options => options.IncludeScopes = false);
    }

    private static void Configure(IServiceProvider services, LoggerProviderBuilder logging, SentryOptions options)
    {
        // The SDK's stand-down DSN: nothing is sent, log lines included.
        if (string.IsNullOrEmpty(options.Dsn))
        {
            return;
        }

        var httpClientFactory = services.GetRequiredService<IOptions<OtlpExporterOptions>>().Value.HttpClientFactory;
        logging.AddProcessor(new BatchLogRecordExportProcessor(new SentryLogExporter(options, httpClientFactory)));
    }
}
