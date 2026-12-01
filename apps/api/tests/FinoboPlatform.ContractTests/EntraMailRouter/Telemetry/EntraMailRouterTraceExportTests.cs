using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.EntraMailRouter;
using FinoboPlatform.EntraMailRouter.OtpSend;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;
using Resend;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.Telemetry;

/// <summary>
/// The router's request spans as the pipeline exports them to Sentry's OTLP endpoint: scrubbed, on a trace of
/// their own, tied to the router's issue, and none for <c>/health</c>.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class EntraMailRouterTraceExportTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    /// <summary>A trace id a caller announces.</summary>
    private const string CallerTraceId = "0af7651916cd43dd8448eb211c80319c";

    private static readonly Guid OurTenant = SyntheticAuthenticationEvents.Tenant.TenantId;

    [Fact]
    public async Task Exports_the_callouts_span_through_the_scrubbing_exporter()
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        Assert.Equal(HttpStatusCode.OK, await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant)));
        await ExportAsync(host, spans: 1);

        Assert.Equal(new Uri("https://o0.ingest.sentry.io/api/0/integration/otlp/v1/traces"), Assert.Single(otlp.Requests).Uri);
        Assert.Equal("entra-mail-router", Assert.Single(otlp.Resources)["service.name"]);
        var span = Assert.Single(otlp.Spans);
        Assert.Equal(OtpSendEndpoints.Route, span.Attributes["url.path"]);

        // The address key rule passes a span's host.
        Assert.Equal("localhost", span.Attributes["server.address"]);
    }

    [Fact]
    public async Task Exports_the_resend_call_as_a_child_of_the_callouts_span_without_the_code_or_the_recipient()
    {
        // Short of 1, so the child's rate can only have come from the host's setting.
        const double sampleRate = 0.9999999;
        using var resend = LoopbackServer.Start(context => LoopbackServer.Json(context, ScriptedResendHandler.Accepted));
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp, tracesSampleRate: sampleRate, configure: builder => SendThroughASocket(builder, resend));

        Assert.Equal(HttpStatusCode.OK, await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant)));
        await ExportAsync(host, spans: 2);

        var callout = Assert.Single(otlp.Spans, span => span.Attributes.ContainsKey("url.path"));
        var send = Assert.Single(otlp.Spans, span => span.ParentSpanId == callout.SpanId);
        Assert.Equal((callout.TraceId, $"{resend.Address.AbsoluteUri}emails"), (send.TraceId, send.Attributes["url.full"]));
        Assert.Equal("127.0.0.1", send.Attributes["server.address"]);
        Assert.Equal(sampleRate, send.Attributes.GetValueOrDefault(TracingStartup.ClientSampleRateAttribute));

        var shipped = string.Join('\n', otlp.Requests.Select(export => Encoding.UTF8.GetString(export.Body)));
        Assert.All(
            [OtpSendCalloutSamples.Code, "callout.recipient"],
            text => Assert.DoesNotContain(text, shipped, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Gives_its_span_its_own_sample_rate()
    {
        // Short of 1, so the rate on the span is the configured one, and the span is all but certain to be sampled.
        const double sampleRate = 0.9999999;
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp, tracesSampleRate: sampleRate);

        await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));
        await ExportAsync(host, spans: 1);

        Assert.Equal(sampleRate, Assert.Single(otlp.Spans).Attributes[TracingStartup.ClientSampleRateAttribute]);
    }

    [Fact]
    public async Task Exports_no_span_for_the_health_probe()
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        using var health = await host.Client.GetAsync(EntraMailRouterStartup.HealthRoute, TestContext.Current.CancellationToken);
        await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));
        await ExportAsync(host, spans: 1);

        // The callout's span proves tracing was on for the same host.
        Assert.Equal(OtpSendEndpoints.Route, Assert.Single(otlp.Spans).Attributes["url.path"]);
    }

    [Theory]
    [InlineData("traceparent", $"00-{CallerTraceId}-b7ad6b7169203331-01")]
    [InlineData("sentry-trace", $"{CallerTraceId}-b7ad6b7169203331-1")]
    public async Task Starts_its_own_trace_whatever_trace_the_callout_announces(string header, string value)
    {
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp);

        await PostCalloutAsync(
            host,
            OtpSendEndpoints.Route,
            (header, value),
            ("baggage", $"sentry-trace_id={CallerTraceId},sentry-sample_rate=1,sentry-sampled=true"));
        await ExportAsync(host, spans: 1);

        Assert.NotEqual(CallerTraceId, Assert.Single(otlp.Spans).TraceId);
    }

    [Fact]
    public async Task Ships_neither_the_code_nor_the_recipient_in_the_span_of_a_code_it_could_not_mail()
    {
        var query = $"?code={OtpSendCalloutSamples.Code}&to={OtpSendCalloutSamples.Address}";
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(
            otlp,
            ScriptedResendHandler.Refusing(HttpStatusCode.UnprocessableEntity),
            new Dictionary<string, string?>(SyntheticAuthenticationEvents.Settings())
            {
                ["OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION"] = "true",
            });

        await PostCalloutAsync(host, OtpSendEndpoints.Route + query);
        await ExportAsync(host, spans: 1);

        // The instrumentation passed the code and the recipient on in the query, so their absence below is the scrub's.
        Assert.Equal(query, Assert.Single(host.Services.GetRequiredService<EndedSpans>().Queries));
        Assert.Equal("?code=[Filtered]&to=[Filtered]", Assert.Single(otlp.Spans).Attributes["url.query"]);

        var shipped = Encoding.UTF8.GetString(Assert.Single(otlp.Requests).Body);
        Assert.All(
            [OtpSendCalloutSamples.Code, "callout.recipient"],
            text => Assert.DoesNotContain(text, shipped, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ties_the_issue_to_the_callouts_span_and_sends_no_transaction()
    {
        var otlp = new CapturingOtlpHandler();
        var sentry = new CapturingSentryTransport();
        await using var host = await StartAsync(otlp, ScriptedResendHandler.Refusing(HttpStatusCode.UnprocessableEntity), sentry: sentry);

        Assert.Equal(HttpStatusCode.BadGateway, await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant)));
        await ExportAsync(host, spans: 1);
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        var issueTrace = sentry.Item("event").GetProperty("contexts").GetProperty("trace").GetProperty("trace_id").GetString();
        Assert.Equal(issueTrace, Assert.Single(otlp.Spans).TraceId);
        Assert.Empty(sentry.Envelopes("transaction"));
    }

    /// <summary>The sample callout, as the service sends it from our tenant, to <paramref name="path"/>.</summary>
    private static async Task PostCalloutAsync(EntraMailRouterHost host, string path, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(OtpSendCalloutSamples.Body(OurTenant), Encoding.UTF8, "application/json"),
        };

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SyntheticAuthenticationEvents.ServiceToken());
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task ExportAsync(EntraMailRouterHost host, int spans)
    {
        await host.Services.GetRequiredService<EndedSpans>().WaitAsync(spans);
        Assert.True(host.Services.GetRequiredService<TracerProvider>().ForceFlush());
    }

    // Resend over a real socket to the loopback server, since only the socket handler starts a call's span.
    private static void SendThroughASocket(WebApplicationBuilder builder, LoopbackServer resend)
    {
        builder.Services.Configure<ResendClientOptions>(options => options.ApiUrl = resend.Address.AbsoluteUri);
        builder.Services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler()));
    }

    private static Task<EntraMailRouterHost> StartAsync(
        CapturingOtlpHandler otlp,
        ScriptedResendHandler? resend = null,
        Dictionary<string, string?>? settings = null,
        CapturingSentryTransport? sentry = null,
        double tracesSampleRate = 1.0,
        Action<WebApplicationBuilder>? configure = null) =>
        EntraMailRouterHost.StartAsync(
            settings: settings,
            resend: resend,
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
                configure?.Invoke(builder);
            });
}
