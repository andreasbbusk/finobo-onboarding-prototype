using FinoboPlatform.Api;
using FinoboPlatform.Api.Http;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

/// <summary>The request-log fields in and out, and the headers that must never reach a log line.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class RequestLoggingTests
{
    private const string ConnectionAddress = "198.51.100.50";

    private const string MiddlewareCategory = "FinoboPlatform.Api.Telemetry.Logging.RequestLoggingMiddleware";

    [Fact]
    public async Task Logs_the_arrival_fields_but_not_the_client_address()
    {
        var arrival = Arrival(await RunProbeAsync());

        Assert.Equal("GET", arrival.Fields["Method"]);
        Assert.Equal(PlatformTestHost.ClientIpProbe, arrival.Fields["Url"]);
        Assert.NotNull(arrival.Fields["Hostname"]);
        Assert.NotNull(arrival.Fields["RequestId"]);
        Assert.DoesNotContain(ConnectionAddress, Flatten(arrival), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Logs_the_completion_fields_pino_logs()
    {
        var completion = Completion(await RunProbeAsync());

        Assert.Equal(200, completion.Fields["StatusCode"]);
        Assert.NotNull(completion.Fields["ResponseTimeMs"]);
        Assert.NotNull(completion.Fields["RequestId"]);
    }

    [Fact]
    public async Task Uses_one_request_id_for_both_lines_of_a_request()
    {
        var records = await RunProbeAsync();

        Assert.Equal(Arrival(records).Fields["RequestId"], Completion(records).Fields["RequestId"]);
    }

    [Fact]
    public async Task Never_logs_an_authorization_cookie_or_proxy_secret_header()
    {
        var records = await RunProbeAsync(
            ("Authorization", "Bearer eyJsecret"),
            ("Cookie", "finobo_at=cookievalue"),
            (PlatformHeaders.ProxySecret, "test-proxy-secret"));

        var logged = string.Join('\n', records.Select(Flatten));

        Assert.Contains("request completed", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJsecret", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("cookievalue", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("test-proxy-secret", logged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Logs_nothing_in_the_test_environment()
    {
        var records = await RunProbeAsync(environmentName: PlatformEnvironments.Test);

        Assert.DoesNotContain(records, IsMiddlewareLine);
    }

    [Fact]
    public async Task Logs_nothing_for_a_health_probe_that_succeeds()
    {
        var records = await SendAsync(
            client => client.GetAsync(HealthRoute.Path, TestContext.Current.CancellationToken),
            client => client.GetAsync(PlatformTestHost.ClientIpProbe, TestContext.Current.CancellationToken));

        // The probe request after it proves the capture was live.
        var lines = records.Where(IsMiddlewareLine).ToList();
        Assert.Equal(2, lines.Count);
        Assert.Equal(PlatformTestHost.ClientIpProbe, Arrival(lines).Fields["Url"]);
        Assert.DoesNotContain(lines, line => Flatten(line).Contains(HealthRoute.Path, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Logs_one_warning_without_caller_fields_for_a_health_probe_that_fails()
    {
        // A POST reaches the 404 fallback: a non-2xx answer on this path with no fault injected.
        var records = await SendAsync(
            client => client.PostAsync(HealthRoute.Path, content: null, TestContext.Current.CancellationToken));

        var line = Assert.Single(records, IsMiddlewareLine);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal(HealthRoute.Path, line.Fields["Path"]);
        Assert.Equal(404, line.Fields["StatusCode"]);
        Assert.Equal(
            ["Path", "ResponseTimeMs", "StatusCode", "{OriginalFormat}"],
            line.Fields.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Logs_a_path_that_only_starts_with_health_as_any_other_request()
    {
        var records = await SendAsync(
            client => client.GetAsync(HealthRoute.Path + "z", TestContext.Current.CancellationToken));

        Assert.Equal(404, Completion(records).Fields["StatusCode"]);
        Assert.Equal(LogLevel.Information, Arrival(records).Level);
    }

    private static bool IsMiddlewareLine(CapturedLog record) =>
        string.Equals(record.Category, MiddlewareCategory, StringComparison.Ordinal);

    private static CapturedLog Arrival(IReadOnlyCollection<CapturedLog> records) =>
        Assert.Single(records, record => IsMiddlewareLine(record) && record.Fields.ContainsKey("Method"));

    private static CapturedLog Completion(IReadOnlyCollection<CapturedLog> records) =>
        Assert.Single(records, record => IsMiddlewareLine(record) && record.Fields.ContainsKey("StatusCode"));

    private static string Flatten(CapturedLog record) =>
        $"{record.Message} {string.Join(' ', record.Fields.Select(field => $"{field.Key}={field.Value}"))}";

    private static Task<IReadOnlyCollection<CapturedLog>> RunProbeAsync(
        params (string Name, string Value)[] headers) =>
        RunProbeAsync("Development", headers);

    private static Task<IReadOnlyCollection<CapturedLog>> RunProbeAsync(
        string environmentName,
        params (string Name, string Value)[] headers) =>
        CaptureAsync(environmentName, headers);

    private static async Task<IReadOnlyCollection<CapturedLog>> CaptureAsync(
        string environmentName,
        (string Name, string Value)[] headers)
    {
        var provider = new CapturingLoggerProvider();
        await using var host = await PlatformTestHost.StartAsync(
            environmentName: environmentName,
            configure: builder => builder.Logging.AddProvider(provider));

        var withConnection = headers
            .Prepend((PlatformTestHost.RemoteIpHeader, ConnectionAddress))
            .ToArray();

        await host.GetProbeAsync(PlatformTestHost.ClientIpProbe, withConnection);
        return provider.Records.ToList();
    }

    private static async Task<IReadOnlyCollection<CapturedLog>> SendAsync(
        params Func<HttpClient, Task<HttpResponseMessage>>[] requests)
    {
        var provider = new CapturingLoggerProvider();
        await using var host = await PlatformTestHost.StartAsync(
            environmentName: "Staging",
            configure: builder => builder.Logging.AddProvider(provider));

        foreach (var request in requests)
        {
            using var response = await request(host.Client);
        }

        return provider.Records.ToList();
    }
}
