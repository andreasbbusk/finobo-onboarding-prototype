using OpenTelemetry.Exporter;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>Where the OTLP exporters send to, and what Sentry reads off what they send. See <c>docs/api/shared/telemetry/sentry/traces.md</c>.</summary>
internal static class SentryOtlpEndpoint
{
    /// <summary>The attribute Sentry reads the environment from.</summary>
    internal const string EnvironmentAttribute = "sentry.environment";

    /// <summary>The attribute Sentry reads the release from.</summary>
    internal const string ReleaseAttribute = "sentry.release";

    /// <summary>The header Sentry authenticates an export by, and the SDK an envelope.</summary>
    internal const string AuthHeader = "X-Sentry-Auth";

    /// <summary>OTLP options of their own for <paramref name="signal"/>, derived from the DSN as the SDK derives its own address.</summary>
    /// <param name="signal">The endpoint's last path segment: <c>traces</c> or <c>logs</c>.</param>
    /// <param name="httpClientFactory">Builds the client the exports are sent with.</param>
    internal static OtlpExporterOptions Options(SentryOptions options, Func<HttpClient> httpClientFactory, string signal)
    {
        var dsn = new Uri(options.Dsn ?? throw new ArgumentException("Sentry has no DSN to export to.", nameof(options)));
        var projectStart = dsn.AbsolutePath.LastIndexOf('/') + 1;
        var path = $"{dsn.AbsolutePath[..projectStart]}api/{dsn.AbsolutePath[projectStart..]}/integration/otlp/v1/{signal}";

        return new OtlpExporterOptions
        {
            Endpoint = new UriBuilder(dsn.Scheme, dsn.Host, dsn.Port, path).Uri,
            Protocol = OtlpExportProtocol.HttpProtobuf,
            Headers = $"{AuthHeader}=sentry sentry_key={dsn.UserInfo.Split(':')[0]}",
            HttpClientFactory = httpClientFactory,
        };
    }
}
