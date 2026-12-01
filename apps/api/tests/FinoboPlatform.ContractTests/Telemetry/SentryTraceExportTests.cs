using System.Text;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

/// <summary>
/// Request spans as the pipeline exports them to Sentry's OTLP endpoint: scrubbed on the export thread,
/// tied to the request's error event, and none for <c>/health</c>.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class SentryTraceExportTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    /// <summary>The proxy secret the host is configured with, which our web presents.</summary>
    private const string WebProxySecret = "proxy-secret-under-test";

    /// <summary>A trace id the web would announce.</summary>
    private const string WebTraceId = "0af7651916cd43dd8448eb211c80319c";

    [Fact]
    public async Task Exports_a_request_span_to_the_otlp_endpoint_the_dsn_names()
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        await host.GetProbeAsync(PlatformTestHost.ClientIpProbe);
        await ExportAsync(host, spans: 1);

        var request = Assert.Single(otlp.Requests);
        Assert.Equal(new Uri("https://o0.ingest.sentry.io/api/0/integration/otlp/v1/traces"), request.Uri);
        Assert.Equal("sentry sentry_key=examplePublicKey", request.SentryAuth);
        Assert.Equal(PlatformTestHost.ClientIpProbe, Assert.Single(otlp.Spans).Attributes["url.path"]);
    }

    [Fact]
    public async Task Names_the_service_on_the_exported_resource()
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        await host.GetProbeAsync(PlatformTestHost.ClientIpProbe);
        await ExportAsync(host, spans: 1);

        Assert.Equal("finobo-api", Assert.Single(otlp.Resources)["service.name"]);
    }

    [Fact]
    public async Task Exports_no_span_for_the_health_probe()
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        await host.GetProbeAsync(HealthRoute.Path);
        await host.GetProbeAsync(PlatformTestHost.ClientIpProbe);
        await ExportAsync(host, spans: 1);

        // The probe's span proves tracing was on for the same host.
        Assert.Equal(PlatformTestHost.ClientIpProbe, Assert.Single(otlp.Spans).Attributes["url.path"]);
    }

    [Fact]
    public async Task Continues_the_webs_trace_at_the_webs_sample_rate_on_the_request_and_its_calls()
    {
        using var server = LoopbackServer.Start();
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        await ContinueTraceAsync(host, WebTraceId, WebProxySecret, sampleRate: "0.1", CallingPath(server));
        await ExportAsync(host, spans: 2);

        Assert.Equal(
            [(WebTraceId, 0.1), (WebTraceId, 0.1)],
            otlp.Spans.Select(span => (span.TraceId, span.Attributes.GetValueOrDefault(TracingStartup.ClientSampleRateAttribute))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-the-secret")]
    public async Task Starts_its_own_trace_at_its_own_rate_for_a_caller_without_the_proxy_secret(string? proxySecret)
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        await ContinueTraceAsync(host, WebTraceId, proxySecret, sampleRate: "1e-9");
        await ExportAsync(host, spans: 1);

        var span = Assert.Single(otlp.Spans);
        Assert.NotEqual(WebTraceId, span.TraceId);
        Assert.Equal(1.0, span.Attributes[TracingStartup.ClientSampleRateAttribute]);
    }

    [Fact]
    public async Task Records_no_trace_a_caller_without_the_proxy_secret_forces_where_it_samples_none()
    {
        const string controlTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp, tracesSampleRate: 0);

        await ContinueTraceAsync(host, WebTraceId, proxySecret: null, sampleRate: "1e-9");
        await host.GetProbeAsync(PlatformTestHost.ClientIpProbe, ("traceparent", $"00-{WebTraceId}-b7ad6b7169203331-01"));

        // The web's trace is still continued, after the two above, so either of them recorded would be exported too.
        await ContinueTraceAsync(host, controlTraceId, WebProxySecret, sampleRate: "0.1");
        await ExportAsync(host, spans: 1);

        Assert.Equal(controlTraceId, Assert.Single(otlp.Spans).TraceId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1.5")]
    [InlineData("0")]
    [InlineData("-0.5")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("garbage")]
    public async Task Leaves_the_sample_rate_unset_where_the_web_names_no_usable_one(string? sampleRate)
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        await ContinueTraceAsync(host, WebTraceId, WebProxySecret, sampleRate);
        await ExportAsync(host, spans: 1);

        var span = Assert.Single(otlp.Spans);
        Assert.Equal(WebTraceId, span.TraceId);
        Assert.DoesNotContain(TracingStartup.ClientSampleRateAttribute, span.Attributes.Keys);
    }

    [Fact]
    public async Task Gives_a_trace_this_host_sampled_its_own_sample_rate_on_the_request_and_its_calls()
    {
        // Short of 1, so the rate on the span is the configured one, and the span is all but certain to be sampled.
        const double sampleRate = 0.9999999;
        using var server = LoopbackServer.Start();
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp, tracesSampleRate: sampleRate);

        await host.GetProbeAsync(CallingPath(server));
        await ExportAsync(host, spans: 2);

        Assert.Equal([sampleRate, sampleRate], otlp.Spans.Select(span => span.Attributes.GetValueOrDefault(TracingStartup.ClientSampleRateAttribute)));
    }

    [Fact]
    public async Task Gives_a_trace_that_starts_outside_a_request_this_hosts_sample_rate()
    {
        // Short of 1, so the rate on the span is the configured one, and the span is all but certain to be sampled.
        const double sampleRate = 0.9999999;
        using var server = LoopbackServer.Start();
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp, tracesSampleRate: sampleRate);

        // A call outside any request, as a background job or a startup check makes one.
        using var client = new HttpClient();
        using var response = await client.GetAsync(server.Address, TestContext.Current.CancellationToken);
        await ExportAsync(host, spans: 1);

        var span = Assert.Single(otlp.Spans);
        Assert.Equal((string.Empty, sampleRate), (span.ParentSpanId, span.Attributes[TracingStartup.ClientSampleRateAttribute]));
    }

    [Fact]
    public async Task Gives_the_span_the_trace_environment_and_release_of_its_error_event()
    {
        var otlp = new CapturingOtlpHandler();
        var sentry = new CapturingSentryTransport();
        await using var host = await StartAsync(otlp, sentry);

        await host.GetProbeAsync(PlatformTestHost.ThrowingProbe + "?email=probe");
        await ExportAsync(host, spans: 1);
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        var span = Assert.Single(otlp.Spans);
        var errorEvent = sentry.Item("event");
        Assert.Equal(errorEvent.GetProperty("contexts").GetProperty("trace").GetProperty("trace_id").GetString(), span.TraceId);
        Assert.Equal("staging", span.Attributes[SentryOtlpEndpoint.EnvironmentAttribute]);
        Assert.Equal(errorEvent.GetProperty("environment").GetString(), span.Attributes[SentryOtlpEndpoint.EnvironmentAttribute]);
        Assert.Equal("FinoboPlatform.ContractTests", span.Attributes[SentryOtlpEndpoint.ReleaseAttribute]);
        Assert.Equal(errorEvent.GetProperty("release").GetString(), span.Attributes[SentryOtlpEndpoint.ReleaseAttribute]);
    }

    [Fact]
    public async Task Redacts_personal_data_in_span_attributes_and_sends_no_events_or_links()
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        // %2540 decodes to the %40 a URL carries an escaped email in.
        await host.GetProbeAsync(
            $"{PlatformTestHost.TracedProbe}/jane.doe%40example.dk?text=kunde@example.dk 010190-1234 %2B45 12 34 56 78 jane.doe%2540example.dk");
        await ExportAsync(host, spans: 1);

        var span = Assert.Single(otlp.Spans);
        Assert.Equal($"{PlatformTestHost.TracedProbe}/[Filtered]", span.Attributes["url.path"]);
        Assert.Equal("?text=[Filtered]", span.Attributes["url.query"]);
        Assert.Equal("[Filtered] [Filtered] [Filtered] [Filtered]", span.Attributes[PlatformTestHost.ProbeTextTag]);
        Assert.Equal("[Filtered]", span.Attributes[PlatformTestHost.ProbeTokenTag]);
        Assert.Equal((0, 0), (span.EventCount, span.LinkCount));

        var shipped = string.Join('\n', otlp.Requests.Select(request => Encoding.UTF8.GetString(request.Body)));
        Assert.All(["jane.doe", "kunde", "010190", "56 78"], text => Assert.DoesNotContain(text, shipped, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Redacts_a_percent_encoded_phone_in_the_path()
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        // The server hands the instrumentation the decoded path; the shared cases pin a path still encoded.
        await host.GetProbeAsync($"{PlatformTestHost.TracedProbe}/%2B4512345678");
        await ExportAsync(host, spans: 1);

        Assert.Equal($"{PlatformTestHost.TracedProbe}/[Filtered]", Assert.Single(otlp.Spans).Attributes["url.path"]);
        Assert.DoesNotContain("12345678", Encoding.UTF8.GetString(Assert.Single(otlp.Requests).Body), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ships_no_query_value_with_the_instrumentations_query_redaction_off()
    {
        const string query = "?query=Vestergade%2012,%202.%20tv,%208000%20Aarhus&q=+4512345678&page=2";
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(
            otlp,
            settings: new Dictionary<string, string?> { ["OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION"] = "true" });

        await host.GetProbeAsync(PlatformTestHost.ClientIpProbe + query);
        await ExportAsync(host, spans: 1);

        // The instrumentation passed the query on as sent, so the filtering below is the scrub's.
        Assert.Equal(query, Assert.Single(host.Services.GetRequiredService<EndedSpans>().Queries));
        Assert.Equal("?query=[Filtered]&q=[Filtered]&page=[Filtered]", Assert.Single(otlp.Spans).Attributes["url.query"]);
    }

    [Fact]
    public async Task Drops_a_span_it_cannot_scrub_and_exports_the_rest()
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp, tagValue: new SpanTagValue(() => throw new InvalidOperationException("unreadable")));

        await host.GetProbeAsync($"{PlatformTestHost.TracedProbe}/unreadable");
        await host.GetProbeAsync(PlatformTestHost.ClientIpProbe);

        // One flush after both ended, so they share a batch: a serializer failure would lose the healthy one too.
        await ExportAsync(host, spans: 2);

        Assert.Equal(PlatformTestHost.ClientIpProbe, Assert.Single(otlp.Spans).Attributes["url.path"]);
    }

    [Fact]
    public async Task Scrubs_on_the_batch_export_thread()
    {
        var threads = new List<string?>();
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp, tagValue: new SpanTagValue(() =>
        {
            threads.Add(Thread.CurrentThread.Name);
            return "read";
        }));

        await host.GetProbeAsync($"{PlatformTestHost.TracedProbe}/thread");
        await ExportAsync(host, spans: 1);

        Assert.Equal("read", Assert.Single(otlp.Spans).Attributes[PlatformTestHost.ProbeValueTag]);
        Assert.Equal([$"OpenTelemetry-BatchExportProcessor-{nameof(SentryTraceExporter)}"], threads);
    }

    /// <summary>
    /// A request in a sampled trace, announced as the web announces it, with no proxy secret or no baggage where
    /// that argument is null.
    /// </summary>
    private static Task<string> ContinueTraceAsync(
        PlatformTestHost host,
        string traceId,
        string? proxySecret,
        string? sampleRate,
        string path = PlatformTestHost.ClientIpProbe)
    {
        List<(string Name, string Value)> headers = [("sentry-trace", $"{traceId}-b7ad6b7169203331-1")];
        if (proxySecret is not null)
        {
            headers.Add((PlatformHeaders.ProxySecret, proxySecret));
        }

        if (sampleRate is not null)
        {
            headers.Add(("baggage", $"sentry-trace_id={traceId},sentry-sample_rate={sampleRate},sentry-sampled=true"));
        }

        return host.GetProbeAsync(path, [.. headers]);
    }

    private static string CallingPath(LoopbackServer server) =>
        $"{PlatformTestHost.CallingProbe}?url={Uri.EscapeDataString(server.Address.AbsoluteUri)}";

    private static async Task ExportAsync(PlatformTestHost host, int spans)
    {
        await host.Services.GetRequiredService<EndedSpans>().WaitAsync(spans);
        Assert.True(host.Services.GetRequiredService<TracerProvider>().ForceFlush());
    }

    private static Task<PlatformTestHost> StartAsync(
        CapturingOtlpHandler otlp,
        CapturingSentryTransport? sentry = null,
        SpanTagValue? tagValue = null,
        double tracesSampleRate = 1.0,
        Dictionary<string, string?>? settings = null) =>
        PlatformTestHost.StartAsync(
            new Dictionary<string, string?>(settings ?? [])
            {
                [$"{TrustedProxyOptions.SectionName}:{nameof(TrustedProxyOptions.Secret)}"] = WebProxySecret,
            },
            environmentName: "Staging",
            configure: builder =>
            {
                builder.Services.Configure<SentryAspNetCoreOptions>(options =>
                {
                    options.Dsn = TestDsn;
                    options.TracesSampleRate = tracesSampleRate;
                    options.Transport = sentry ?? new CapturingSentryTransport();
                    options.AutoSessionTracking = false;
                });
                builder.Services.Configure<OtlpExporterOptions>(options =>
                    options.HttpClientFactory = () => new HttpClient(otlp, disposeHandler: false));
                builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor<EndedSpans>());
                if (tagValue is not null)
                {
                    builder.Services.AddSingleton(tagValue);
                }
            });
}
