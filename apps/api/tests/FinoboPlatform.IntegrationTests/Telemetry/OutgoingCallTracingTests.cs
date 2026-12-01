using System.Net.Http.Json;
using System.Text;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Database;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Address;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Telemetry;

/// <summary>One request's trace as Sentry receives it: its own span, with a child per database command and provider call.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OutgoingCallTracingTests(PlatformDatabaseFixture database)
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    private const string EnrichPath = "/address/enrich";

    /// <summary>The proxy secret the host is configured with, which our web presents.</summary>
    private const string WebProxySecret = "proxy-secret-under-test";

    /// <summary>A trace id the web would announce.</summary>
    private const string WebTraceId = "0af7651916cd43dd8448eb211c80319c";

    /// <summary>An address as a slug, which no redaction rule recognises.</summary>
    private const string Slug = "testvej-42-2100-kobenhavn-o";

    /// <summary>The headers a call could carry a trace to its recipient in.</summary>
    private static readonly string[] TraceHeaders = ["traceparent", "tracestate", "sentry-trace", "baggage"];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_request_exports_its_database_commands_and_provider_calls_as_its_children_with_no_personal_data()
    {
        using var raadtilbolig = LoopbackRaadtilbolig.Start();
        var otlp = new CapturingOtlpHandler();
        await using var app = await StartAsync(otlp, raadtilbolig);

        // The slug goes into the provider's path, which the template replaces.
        // The email goes into the request's query, which the scrub filters.
        using var client = app.GetTestClient();
        using var response = await client.PostAsJsonAsync($"{EnrichPath}?email=jane.doe@example.dk", new { slug = Slug }, Cancellation);
        var request = await ExportedAsync(app, otlp, $"POST {EnrichPath}");

        var children = otlp.Spans.Where(span => span.ParentSpanId == request.SpanId).ToList();
        Assert.Contains(children, span => span.Attributes.GetValueOrDefault("db.system.name") is "postgresql");
        var housing = Assert.Single(children, span => span.Attributes.ContainsKey("url.template"));
        Assert.Equal("/v3/bolig/{slug}", housing.Attributes["url.template"]);
        Assert.Equal($"{raadtilbolig.Address.AbsoluteUri}v3/bolig/{{slug}}", housing.Attributes["url.full"]);
        Assert.Equal("127.0.0.1", housing.Attributes["server.address"]);
        Assert.Equal("?email=[Filtered]", request.Attributes["url.query"]);

        var shipped = string.Join('\n', otlp.Requests.Select(export => Encoding.UTF8.GetString(export.Body)));
        Assert.All(["testvej", "jane.doe"], text => Assert.DoesNotContain(text, shipped, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_call_made_for_a_request_that_continues_the_webs_trace_carries_no_trace_header()
    {
        using var raadtilbolig = LoopbackRaadtilbolig.Start();
        var otlp = new CapturingOtlpHandler();
        await using var app = await StartAsync(otlp, raadtilbolig);

        await ContinueWebTraceAsync(app, sampleRate: "1");

        // The token call keeps Sentry's handler and the housing call does not, so both kinds of client are covered.
        Assert.Equal(WebTraceId, (await ExportedAsync(app, otlp, $"POST {EnrichPath}")).TraceId);
        Assert.Equal(["/oauth2/token", "/v3/bolig/" + Slug], raadtilbolig.Requests.Select(call => call.Path));
        Assert.All(raadtilbolig.Requests, call => Assert.Equal([], TraceHeaders.Intersect(call.Headers.AllKeys, StringComparer.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task Every_span_of_a_request_that_continues_the_webs_trace_carries_the_webs_sample_rate()
    {
        using var raadtilbolig = LoopbackRaadtilbolig.Start();
        var otlp = new CapturingOtlpHandler();
        await using var app = await StartAsync(otlp, raadtilbolig);

        // Below the host's own rate of 1, so a span that took the host's rate instead would show.
        await ContinueWebTraceAsync(app, sampleRate: "0.1");
        await ExportedAsync(app, otlp, $"POST {EnrichPath}");

        var trace = otlp.Spans.Where(span => span.TraceId == WebTraceId).ToList();
        Assert.Contains(trace, span => span.Attributes.GetValueOrDefault("db.system.name") is "postgresql");
        Assert.All(trace, span => Assert.Equal(0.1, span.Attributes.GetValueOrDefault(TracingStartup.ClientSampleRateAttribute)));
    }

    private static async Task ContinueWebTraceAsync(WebApplication app, string sampleRate)
    {
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, EnrichPath) { Content = JsonContent.Create(new { slug = Slug }) };
        request.Headers.Add("sentry-trace", $"{WebTraceId}-b7ad6b7169203331-1");
        request.Headers.Add("baggage", $"sentry-trace_id={WebTraceId},sentry-sample_rate={sampleRate},sentry-sampled=true");
        request.Headers.Add(PlatformHeaders.ProxySecret, WebProxySecret);
        using var response = await client.SendAsync(request, Cancellation);
    }

    // The client has its response before the server ends the request's span, which ends after its children.
    private static async Task<ExportedSpan> ExportedAsync(WebApplication app, CapturingOtlpHandler otlp, string name)
    {
        var tracing = app.Services.GetRequiredService<TracerProvider>();
        for (var attempt = 0; tracing.ForceFlush() && !otlp.Spans.Any(span => span.Name == name) && attempt < 50; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), Cancellation);
        }

        return Assert.Single(otlp.Spans, span => span.Name == name);
    }

    private async Task<WebApplication> StartAsync(CapturingOtlpHandler otlp, LoopbackRaadtilbolig raadtilbolig)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(raadtilbolig.Settings);
        builder.Configuration[$"ConnectionStrings:{PlatformDatabaseStartup.ConnectionStringName}"] = database.ApplicationConnectionString;
        builder.Configuration[$"{TrustedProxyOptions.SectionName}:{nameof(TrustedProxyOptions.Secret)}"] = WebProxySecret;

        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformTrustedProxy();
        builder.AddPlatformRateLimiting();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformDatabase();
        builder.AddOnboardingModule(databaseRegistered: false);
        builder.AddAddressModule();
        ExportToCapture(builder.Services, otlp);

        var app = builder.Build();
        app.UsePlatformTrustedProxy();
        app.UsePlatformErrorHandling();
        app.UsePlatformRateLimiting();
        app.MapAddressEndpoints();

        await app.StartAsync(Cancellation);
        return app;
    }

    private static void ExportToCapture(IServiceCollection services, CapturingOtlpHandler otlp)
    {
        services.Configure<SentryAspNetCoreOptions>(options =>
        {
            options.Dsn = TestDsn;
            options.TracesSampleRate = 1.0;
            options.Transport = new CapturingSentryTransport();
            options.AutoSessionTracking = false;
        });
        services.Configure<OtlpExporterOptions>(options =>
            options.HttpClientFactory = () => new HttpClient(otlp, disposeHandler: false));
    }
}
