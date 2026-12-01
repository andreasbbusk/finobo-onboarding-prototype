using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>Request traces through OpenTelemetry and the scrubbing exporter to Sentry. See <c>docs/api/shared/telemetry/sentry/traces.md</c>.</summary>
public static class TracingStartup
{
    /// <summary>The span attribute Sentry scales its span counts by.</summary>
    public const string ClientSampleRateAttribute = "sentry.client_sample_rate";

    /// <summary>Samples at the host's <c>TracesSampleRate</c> and exports through <see cref="SentryTraceExporter"/> where a DSN is set.</summary>
    /// <typeparam name="TOptions">The host's Sentry options type, read once the SDK has configured it.</typeparam>
    /// <param name="serviceName">The <c>service.name</c> the host's spans carry.</param>
    /// <param name="propagator">Decides which requests continue the trace their headers announce.</param>
    /// <returns>The builder the host adds its instrumentation to.</returns>
    public static IOpenTelemetryBuilder AddPlatformTracing<TOptions>(
        this IServiceCollection services,
        string serviceName,
        Func<IServiceProvider, TextMapPropagator> propagator)
        where TOptions : SentryOptions
    {
        ArgumentNullException.ThrowIfNull(services);

        // A caller's trace context reaches the request only through the propagator the host passes.
        services.AddSingleton<DistributedContextPropagator>(new NoIncomingTraceContext());

        // A handler built from here on writes traceparent through this propagator, so it sends none to a third party.
        DistributedContextPropagator.Current = DistributedContextPropagator.CreateNoOutputPropagator();

        services.ConfigureOpenTelemetryTracerProvider((provider, tracing) =>
            Configure(provider, tracing, provider.GetRequiredService<IOptions<TOptions>>().Value, propagator(provider)));

        return services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing => tracing.AddPlatformOutgoingCalls());
    }

    private static void Configure(
        IServiceProvider services,
        TracerProviderBuilder tracing,
        SentryOptions options,
        TextMapPropagator propagator)
    {
        Sdk.SetDefaultTextMapPropagator(propagator);

        // Parent-based, so a request that continues a trace keeps the sampling decision it arrived with.
        tracing.SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(options.TracesSampleRate ?? 0.0)));

        // The SDK's stand-down DSN: nothing is sent, spans included.
        if (string.IsNullOrEmpty(options.Dsn))
        {
            return;
        }

        var httpClientFactory = services.GetRequiredService<IOptions<OtlpExporterOptions>>().Value.HttpClientFactory;
        tracing.AddProcessor(new TraceSampleRateProcessor(options.TracesSampleRate));
        tracing.AddProcessor(new BatchActivityExportProcessor(new SentryTraceExporter(options, httpClientFactory)));
    }
}
