using System.Diagnostics;
using System.Globalization;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Sentry.AspNetCore;

namespace FinoboPlatform.Api.Telemetry.Sentry;

/// <summary>Sentry wiring: errors through the Sentry SDK, traces and logs through OpenTelemetry. See <c>docs/api/shared/telemetry/sentry/README.md</c>.</summary>
public static class PlatformSentryStartup
{
    /// <summary>The <c>service.name</c> the API's spans carry.</summary>
    internal const string ServiceName = "finobo-api";

    /// <summary>The baggage entry a Sentry SDK puts its trace's sample rate in.</summary>
    private const string BaggageSampleRate = "sentry-sample_rate";

    /// <summary>Configures the Sentry SDK, the request traces and the log export for this host.</summary>
    public static void AddPlatformSentry(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.WebHost.UseSentry((context, options) => Configure(options, context.HostingEnvironment));
        AddTracing(builder.Services);
    }

    private static void Configure(SentryAspNetCoreOptions options, IWebHostEnvironment environment)
    {
        PlatformSentryOptions.Configure(options, environment);
        options.AddExceptionFilter(new ExpectedClientErrorFilter());

        // The SDK stops tracing, and an error event takes the trace of the span that is current.
        options.UseOtlp();
    }

    private static void AddTracing(IServiceCollection services) =>
        services.AddPlatformTracing<SentryAspNetCoreOptions>(ServiceName, WebPropagator)
            .AddPlatformLogExport<SentryAspNetCoreOptions>()
            .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation(options =>
            {
                options.Filter = context => !HealthRoute.Matches(context.Request.Path.Value);
                options.EnrichWithHttpRequest = (span, _) => TagWebSampleRate(span);
            }));

    // Only a request from the web continues its trace, because another caller could force or suppress tracing
    // with a sampled flag and scale Sentry's counts with a rate.
    private static WebTracePropagator WebPropagator(IServiceProvider services) =>
        new(services.GetRequiredService<IOptions<TrustedProxyOptions>>().Value.Secret);

    // Where the request continues the web's trace, the web's rate is the probability this span was kept under
    // parent-based sampling. A trace that starts here gets this host's rate in TracingStartup.
    private static void TagWebSampleRate(Activity span)
    {
        if (span.HasRemoteParent)
        {
            span.SetTag(TracingStartup.ClientSampleRateAttribute, IncomingSampleRate());
        }
    }

    // The instrumentation has put the request's baggage on Baggage.Current by now. A rate that is no probability
    // stays unset.
    private static double? IncomingSampleRate() =>
        double.TryParse(Baggage.GetBaggage(BaggageSampleRate), NumberStyles.Float, CultureInfo.InvariantCulture, out var rate)
        && rate is > 0 and <= 1
            ? rate
            : null;
}
