using System.Net;
using System.Reflection;
using System.Text.Json;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

/// <summary>
/// Sentry as the pipeline wires it: an unhandled exception is captured, redacted and tagged with
/// its request, and the configuration that must not drift is pinned.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class SentryPipelineTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    /// <summary>The variable the SDK reads a DSN from when nothing else supplies one.</summary>
    private const string DsnVariable = "SENTRY_DSN";

    private const string CustomerEmail = "kunde@example.dk";

    private const string ClientIp = "198.51.100.77";

    private const string ProxySecret = "proxy-secret-under-test";

    // An address as the address search receives it, which no value rule matches.
    private const string TypedAddress = "Testvej%2042";

    private const string QueryToken = "query-token-under-test";

    /// <summary>A release a deployment would set in <c>SENTRY_RELEASE</c>.</summary>
    private const string ReleaseFromEnvironment = "finobo-api@release-under-test";

    [Fact]
    public async Task Captures_an_unhandled_exception_as_an_error_event_and_no_transaction()
    {
        var (transport, _) = await ProvokeAsync();

        // The request's trace goes to OpenTelemetry, so the SDK sends the error event alone.
        Assert.Equal(Assert.Single(transport.Payloads), Assert.Single(transport.Envelopes("event")));
    }

    [Fact]
    public async Task Keeps_personal_data_on_the_error_event_and_out_of_its_breadcrumbs()
    {
        var errorEvent = await ProvokeWithQueryAsync();
        var breadcrumbs = errorEvent.GetProperty("breadcrumbs").GetRawText();

        Assert.Equal(
            $"?query=Testvej 42&token=[Filtered]&email={CustomerEmail}",
            QueryString(errorEvent));
        Assert.Contains(CustomerEmail, ExceptionValue(errorEvent), StringComparison.Ordinal);
        Assert.Contains("[Filtered]", breadcrumbs, StringComparison.Ordinal);
        Assert.DoesNotContain("Testvej", breadcrumbs, StringComparison.Ordinal);
        Assert.DoesNotContain(CustomerEmail, breadcrumbs, StringComparison.Ordinal);
        Assert.DoesNotContain(QueryToken, errorEvent.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ships_no_client_ip_or_proxy_secret_from_the_request_headers()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartCapturingHostAsync(transport);

        await host.GetProbeAsync(
            $"{PlatformTestHost.ThrowingProbe}?email={CustomerEmail}",
            (PlatformHeaders.ClientIp, ClientIp),
            (PlatformHeaders.ProxySecret, ProxySecret),
            ("X-Forwarded-For", ClientIp),
            ("X-Real-IP", ClientIp),
            ("Forwarded", $"for={ClientIp}"));
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        var shipped = Assert.Single(transport.Envelopes("event"));

        Assert.Contains($"\"{PlatformHeaders.ClientIp}\":\"[Filtered]\"", shipped, StringComparison.Ordinal);
        Assert.Contains($"\"{PlatformHeaders.ProxySecret}\":\"[Filtered]\"", shipped, StringComparison.Ordinal);
        Assert.DoesNotContain(ClientIp, shipped, StringComparison.Ordinal);
        Assert.DoesNotContain(ProxySecret, shipped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_address_clients_urls_out_of_sentry()
    {
        await using var host = await StartCapturingHostAsync(
            new CapturingSentryTransport(),
            services: services => services.AddPlatformRaadtilbolig(new RaadtilboligOptions()));
        var handlers = host.Services.GetRequiredService<IHttpMessageHandlerFactory>();

        var token = Chain(handlers.CreateHandler(RaadtilboligAccessTokens.ClientName)).ToList();
        var transport = Chain(handlers.CreateHandler(RaadtilboligTransport.ClientName)).ToList();

        // The token client keeps both, so an absence below is not a wiring that adds neither.
        Assert.Contains(token, IsSentry);
        Assert.Contains(token, IsLogging);
        Assert.DoesNotContain(transport, IsSentry);
        Assert.DoesNotContain(transport, IsLogging);
    }

    [Fact]
    public async Task Leaves_the_release_readable()
    {
        var (transport, _) = await ProvokeAsync();

        Assert.Contains("\"release\":\"FinoboPlatform.ContractTests\"", Assert.Single(transport.Envelopes("event")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tags_the_event_with_the_request_id_the_logs_carry()
    {
        var (transport, records) = await ProvokeAsync();

        var loggedRequestId = records
            .Single(record =>
                record.Category.EndsWith("RequestLoggingMiddleware", StringComparison.Ordinal)
                && record.Fields.ContainsKey("StatusCode"))
            .Fields["RequestId"];

        Assert.Contains(
            $"\"RequestId\":\"{loggedRequestId}\"",
            Assert.Single(transport.Envelopes("event")),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pins_the_configuration_that_must_not_drift()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var options = SentryOptionsOf(host);

        Assert.False(options.SendDefaultPii);
        Assert.False(options.EnableLogs);
        Assert.Equal(LogLevel.None, options.MinimumEventLevel);
        Assert.Equal("test", options.Environment);
    }

    [Fact]
    public async Task Disables_the_sdk_when_nothing_supplies_a_dsn()
    {
        var supplied = Environment.GetEnvironmentVariable(DsnVariable);
        Environment.SetEnvironmentVariable(DsnVariable, null);
        try
        {
            await using var host = await PlatformTestHost.StartAsync();

            Assert.Equal(SentryConstants.DisableSdkDsnValue, SentryOptionsOf(host).Dsn);
        }
        finally
        {
            Environment.SetEnvironmentVariable(DsnVariable, supplied);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task Takes_the_release_from_the_environment_when_the_configuration_names_none(string? configured)
    {
        var supplied = Environment.GetEnvironmentVariable(PlatformSentryOptions.ReleaseVariable);
        Environment.SetEnvironmentVariable(PlatformSentryOptions.ReleaseVariable, ReleaseFromEnvironment);
        try
        {
            await using var host = await PlatformTestHost.StartAsync(new Dictionary<string, string?> { ["Sentry:Release"] = configured });

            Assert.Equal(ReleaseFromEnvironment, SentryOptionsOf(host).Release);
        }
        finally
        {
            Environment.SetEnvironmentVariable(PlatformSentryOptions.ReleaseVariable, supplied);
        }
    }

    [Fact]
    public async Task Names_no_semver_release_when_nothing_supplies_one()
    {
        var supplied = Environment.GetEnvironmentVariable(PlatformSentryOptions.ReleaseVariable);
        Environment.SetEnvironmentVariable(PlatformSentryOptions.ReleaseVariable, null);
        try
        {
            await using var host = await PlatformTestHost.StartAsync();

            var release = SentryOptionsOf(host).Release;

            // Sentry reads only a package@version release as semver.
            Assert.Equal(Assembly.GetEntryAssembly()?.GetName().Name, release);
            Assert.DoesNotContain('@', release!);
        }
        finally
        {
            Environment.SetEnvironmentVariable(PlatformSentryOptions.ReleaseVariable, supplied);
        }
    }

    [Fact]
    public async Task Keeps_a_dsn_the_configuration_supplies()
    {
        await using var host = await PlatformTestHost.StartAsync(
            new Dictionary<string, string?> { ["Sentry:Dsn"] = TestDsn },
            configure: builder => CapturingOtlpHandler.CaptureExports(builder.Services).Configure<SentryAspNetCoreOptions>(options =>
            {
                options.Transport = new CapturingSentryTransport();
                options.AutoSessionTracking = false;
            }));

        Assert.Equal(TestDsn, SentryOptionsOf(host).Dsn);
    }

    [Fact]
    public void The_client_error_filter_suppresses_expected_client_errors()
    {
        var filter = new ExpectedClientErrorFilter();

        Assert.True(filter.Filter(new UnauthorizedException()));
        Assert.True(filter.Filter(new BadRequestException("nope")));
        Assert.True(filter.Filter(new ConflictException()));
        Assert.True(filter.Filter(new InProgressException()));
        Assert.True(filter.Filter(new TooManyRequestsException()));
        Assert.True(filter.Filter(new SchemaValidationException(ErrorProbes.Issues)));
        Assert.True(filter.Filter(new BadHttpRequestException("Unsupported Media Type", 415)));
    }

    [Fact]
    public void The_client_error_filter_reports_our_own_failures()
    {
        var filter = new ExpectedClientErrorFilter();

        Assert.False(filter.Filter(new InvalidOperationException("a bug")));
        Assert.False(filter.Filter(new InternalErrorException()));
        Assert.False(filter.Filter(new BadGatewayException()));
        Assert.False(filter.Filter(new NotConfirmedException()));
    }

    [Fact]
    public void The_client_error_filter_suppresses_a_providers_own_outage()
    {
        Assert.True(new ExpectedClientErrorFilter().Filter(new BadGatewayException { IsProviderOutage = true }));
    }

    [Fact]
    public void The_client_error_filter_suppresses_a_503_whose_cause_is_already_an_issue()
    {
        Assert.True(new ExpectedClientErrorFilter().Filter(new ServiceUnavailableException("no bank list")));
    }

    [Fact]
    public async Task Creates_an_issue_for_the_server_error_and_none_for_the_client_error()
    {
        var errorEvents = await ProvokeBothAsync();

        var only = Assert.Single(errorEvents);
        Assert.Contains("InvalidOperationException", only, StringComparison.Ordinal);
        Assert.DoesNotContain("UnauthorizedException", only, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Suppresses_a_deliberate_capture_of_a_client_error_too()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartCapturingHostAsync(transport);
        var hub = host.Services.GetRequiredService<IHub>();

        hub.CaptureException(new UnauthorizedException());

        // Paired with one the filter lets through on the same hub, since "nothing arrived" is also true
        // of a hub that never captured.
        hub.CaptureException(new InvalidOperationException("a bug"));
        await hub.FlushAsync(TimeSpan.FromSeconds(5));

        var only = Assert.Single(transport.Envelopes("event"));
        Assert.Contains("InvalidOperationException", only, StringComparison.Ordinal);
        Assert.DoesNotContain("UnauthorizedException", only, StringComparison.Ordinal);
    }

    private static SentryAspNetCoreOptions SentryOptionsOf(PlatformTestHost host) =>
        host.Services.GetRequiredService<IOptions<SentryAspNetCoreOptions>>().Value;

    // Hits the throwing probe with a typed address, a secret and an email in its query; returns the error event
    // as JSON.
    private static async Task<JsonElement> ProvokeWithQueryAsync()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartCapturingHostAsync(transport);

        await host.GetProbeAsync(
            $"{PlatformTestHost.ThrowingProbe}?query={TypedAddress}&token={QueryToken}&email={CustomerEmail}");
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        return transport.Item("event");
    }

    private static string? QueryString(JsonElement item) =>
        item.GetProperty("request").GetProperty("query_string").GetString();

    private static string ExceptionValue(JsonElement errorEvent) =>
        errorEvent.GetProperty("exception").GetProperty("values")[0].GetProperty("value").GetString() ?? "";

    private static IEnumerable<HttpMessageHandler> Chain(HttpMessageHandler handler)
    {
        for (var next = handler as DelegatingHandler; next is not null; next = next.InnerHandler as DelegatingHandler)
        {
            yield return next;
        }
    }

    private static bool IsSentry(HttpMessageHandler handler) => handler is SentryHttpMessageHandler;

    private static bool IsLogging(HttpMessageHandler handler) =>
        handler is LoggingHttpMessageHandler or LoggingScopeHttpMessageHandler;

    private static async Task<(CapturingSentryTransport Transport, IReadOnlyCollection<CapturedLog> Records)>
        ProvokeAsync()
    {
        var transport = new CapturingSentryTransport();
        var logs = new CapturingLoggerProvider();

        await using var host = await PlatformTestHost.StartAsync(
            environmentName: "Staging",
            configure: builder =>
            {
                builder.Logging.AddProvider(logs);
                CapturingOtlpHandler.CaptureExports(builder.Services).Configure<SentryAspNetCoreOptions>(options =>
                {
                    options.Dsn = TestDsn;
                    options.Transport = transport;
                    options.AutoSessionTracking = false;
                });
            });

        await ProvokeServerErrorAsync(host);

        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        return (transport, logs.Records.ToList());
    }

    /// <summary>Hits the 4xx probe and then the 5xx probe, and returns the error events.</summary>
    private static async Task<IReadOnlyList<string>> ProvokeBothAsync()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartCapturingHostAsync(transport);

        using var clientError = await host.Client.GetAsync(
            $"{PlatformTestHost.ErrorProbe}?code=unauthorized",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, clientError.StatusCode);

        await ProvokeServerErrorAsync(host);
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        return transport.Envelopes("event");
    }

    private static async Task ProvokeServerErrorAsync(PlatformTestHost host)
    {
        using var response = await host.Client.GetAsync(
            $"{PlatformTestHost.ThrowingProbe}?email={CustomerEmail}",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    private static Task<PlatformTestHost> StartCapturingHostAsync(
        CapturingSentryTransport transport,
        Action<IServiceCollection>? services = null) =>
        PlatformTestHost.StartAsync(
            environmentName: "Staging",
            configure: builder =>
            {
                CapturingOtlpHandler.CaptureExports(builder.Services).Configure<SentryAspNetCoreOptions>(options =>
                {
                    options.Dsn = TestDsn;
                    options.Transport = transport;
                    options.AutoSessionTracking = false;
                });
                services?.Invoke(builder.Services);
            });
}
