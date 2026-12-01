using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

/// <summary>Which outgoing HTTP calls the API traces.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OutgoingCallTracingTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Exports_no_span_for_the_sentry_sdks_own_envelope_send()
    {
        using var sentry = LoopbackServer.Start();
        var otlp = new CapturingOtlpHandler();
        await using var host = await StartAsync(otlp, $"http://examplePublicKey@{sentry.Address.Authority}/0");
        var hub = host.Services.GetRequiredService<IHub>();

        hub.CaptureMessage("probe");
        await hub.FlushAsync(TimeSpan.FromSeconds(5));

        // A call of our own to the same server, which must still be traced.
        using var client = new HttpClient();
        using var control = await client.GetAsync(new Uri(sentry.Address, "control"), Cancellation);
        Assert.True(host.Services.GetRequiredService<TracerProvider>().ForceFlush());

        Assert.Contains("/api/0/envelope/", sentry.Requests.Select(request => request.Path));
        Assert.Equal(
            [$"{sentry.Address.AbsoluteUri}control"],
            otlp.Spans
                .Select(span => span.Attributes.GetValueOrDefault("url.full") as string)
                .Where(url => url?.StartsWith(sentry.Address.AbsoluteUri, StringComparison.Ordinal) == true));
    }

    // No transport is set, so the SDK sends its envelopes over HTTP to the DSN's host.
    private static Task<PlatformTestHost> StartAsync(CapturingOtlpHandler otlp, string dsn) =>
        PlatformTestHost.StartAsync(configure: builder =>
        {
            builder.Services.Configure<SentryAspNetCoreOptions>(options =>
            {
                options.Dsn = dsn;
                options.TracesSampleRate = 1.0;
                options.AutoSessionTracking = false;
            });
            builder.Services.Configure<OtlpExporterOptions>(options =>
                options.HttpClientFactory = () => new HttpClient(otlp, disposeHandler: false));
        });
}
