using FinoboPlatform.Infrastructure.Http;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using OpenTelemetry.Trace;

namespace FinoboPlatform.Infrastructure.Telemetry;

/// <summary>Spans for the calls a host makes: every HTTP request and every database command. See <c>docs/api/shared/telemetry/sentry/traces.md</c>.</summary>
public static class OutgoingCallTracing
{
    /// <summary>The activity source Npgsql starts a span per command from.</summary>
    private const string NpgsqlSource = "Npgsql";

    /// <summary>Records a span per HTTP request, under the path template its caller set, and per Npgsql command.</summary>
    public static TracerProviderBuilder AddPlatformOutgoingCalls(this TracerProviderBuilder tracing) =>
        tracing
            .AddHttpClientInstrumentation(options =>
            {
                // The Sentry SDK's own envelope sends would each start a trace of their own.
                options.FilterHttpRequestMessage = request => !request.Headers.Contains(SentryOtlpEndpoint.AuthHeader);
                options.EnrichWithHttpRequestMessage = UrlTemplate.Apply;
            })
            .AddSource(NpgsqlSource);
}
