using System.Net;
using FinoboPlatform.Api.HubSpot;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Infrastructure.HubSpot;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.HubSpot;

/// <summary>
/// What a HubSpot call leaves in logs and Sentry: a contact's email or id rides in the path, the logs have no
/// scrubber and Sentry's does not recognise an id, so the path must not leave at all.
/// </summary>
// Builds a host, and building one replaces the Sentry SDK's process-global hub.
[Collection(PlatformHostSuite.Name)]
public sealed class HubSpotTelemetryTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    /// <summary>The contact in the path, as an id, which no redaction rule recognises.</summary>
    private const string ContactSegment = "anna12345";

    /// <summary>A path another client calls, which Sentry must still record, so an absence is not Sentry being off.</summary>
    private const string OtherClientPath = "other.example/sentry-still-records-this";

    private static readonly HubSpotRequest ContactRead = new(
        "contacts.read",
        HttpMethod.Get,
        $"crm/objects/2026-03/contacts/{ContactSegment}");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task No_log_line_or_scope_carries_the_path(bool hasAccessToken)
    {
        var logs = new CapturingLoggerProvider();
        var socket = new ScriptedHubSpotSocket(HttpStatusCode.ServiceUnavailable);
        await using var host = await StartAsync(hasAccessToken, socket, logs);

        await Assert.ThrowsAsync<HubSpotException>(() =>
            host.Services.GetRequiredService<HubSpotTransport>().SendAsync(ContactRead, Cancellation));

        // Something was logged for the call, so the absence below is not an empty log.
        Assert.Contains(logs.Records, record => record.Message.Contains("contacts.read", StringComparison.Ordinal)
            || record.Category.StartsWith("Polly", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Scopes, scope => scope.Contains("anna", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(logs.Records, record => Text(record).Contains("anna", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task No_sentry_breadcrumb_carries_the_path()
    {
        var transport = new CapturingSentryTransport();
        var socket = new ScriptedHubSpotSocket(HttpStatusCode.ServiceUnavailable);
        await using var host = await StartAsync(hasAccessToken: true, socket, sentry: transport);

        var hub = host.Services.GetRequiredService<IHub>();

        // A locked scope of its own, as Sentry's middleware gives a request: without the lock, each log scope pushes a
        // scope of its own, and the breadcrumbs inside it never reach the event.
        using (hub.PushAndLockScope())
        {
            await Assert.ThrowsAsync<HubSpotException>(() =>
                host.Services.GetRequiredService<HubSpotTransport>().SendAsync(ContactRead, Cancellation));
            await OtherClientCallAsync(host);
            hub.CaptureMessage("hubspot telemetry probe");
        }

        await hub.FlushAsync(TimeSpan.FromSeconds(5));

        var shipped = Assert.Single(transport.Payloads);
        Assert.Equal(3, socket.Calls);

        // Sentry kept the other client's URL and this call's retries, so the path's absence is this client's doing.
        Assert.Contains(OtherClientPath, shipped, StringComparison.Ordinal);
        Assert.Contains("HubSpotTransport-hubspot", shipped, StringComparison.Ordinal);
        Assert.DoesNotContain("anna", shipped, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task OtherClientCallAsync(PlatformTestHost host)
    {
        using var response = await host.Services.GetRequiredService<IHttpClientFactory>()
            .CreateClient("other")
            .GetAsync(new Uri($"https://{OtherClientPath}"), Cancellation);
    }

    private static Task<PlatformTestHost> StartAsync(
        bool hasAccessToken,
        ScriptedHubSpotSocket socket,
        CapturingLoggerProvider? logs = null,
        CapturingSentryTransport? sentry = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["HubSpot:AccessToken"] = hasAccessToken ? "test-token" : string.Empty,
            ["HubSpot:PortalId"] = ScriptedHubSpotSocket.PortalId,
            ["HubSpot:RetryDelay"] = "00:00:00",
        };

        return PlatformTestHost.StartAsync(
            settings,
            hasAccessToken ? "Staging" : "Development",
            builder =>
            {
                if (logs is not null)
                {
                    builder.Logging.AddProvider(logs);
                }

                builder.AddPlatformHubSpot();
                builder.Services.ConfigureHttpClientDefaults(client =>
                    client.ConfigurePrimaryHttpMessageHandler(() => socket));
                CapturingOtlpHandler.CaptureExports(builder.Services).Configure<SentryAspNetCoreOptions>(options =>
                {
                    options.Dsn = TestDsn;
                    options.Transport = sentry ?? new CapturingSentryTransport();
                    options.AutoSessionTracking = false;
                });
            });
    }

    private static string Text(CapturedLog record) =>
        $"{record.Message} {string.Join(' ', record.Fields.Values)} {record.Exception}";
}
