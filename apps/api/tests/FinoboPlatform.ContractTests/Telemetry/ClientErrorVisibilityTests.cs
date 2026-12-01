using System.Net;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

/// <summary>
/// 4xx visibility without Sentry's structured logs, which stay off because the redaction walk
/// cannot enumerate a <c>SentryLog</c>'s attributes: one stdout warning per expected client error,
/// carrying the code, while server errors stay at <c>Error</c> with their Sentry Issue.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class ClientErrorVisibilityTests
{
    private const string HandlerCategory = "FinoboPlatform.Api.Errors.PlatformExceptionHandler";

    private const string FrameworkCategory = "Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware";

    [Fact]
    public async Task Logs_an_expected_client_error_as_a_warning_carrying_its_code()
    {
        var records = await ProbeAsync($"{PlatformTestHost.ErrorProbe}?code=unauthorized");

        var line = Assert.Single(records, record => record.Category == HandlerCategory);

        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal("unauthorized", line.Fields["ErrorCode"]);
        Assert.Equal(401, line.Fields["StatusCode"]);
        Assert.Equal(PlatformTestHost.ErrorProbe, line.Fields["Path"]);
        Assert.NotNull(line.Fields["RequestId"]);
    }

    [Fact]
    public async Task Logs_an_unexpected_failure_as_an_error()
    {
        var records = await ProbeAsync($"{PlatformTestHost.ThrowingProbe}?email=kunde@example.dk");

        var line = Assert.Single(records, record => record.Category == HandlerCategory);

        Assert.Equal(LogLevel.Error, line.Level);
        Assert.Equal("internal_error", line.Fields["ErrorCode"]);
    }

    [Fact]
    public async Task Keeps_the_query_string_and_the_details_out_of_the_line()
    {
        var records = await ProbeAsync(PlatformTestHost.DetailsProbe + "?email=kunde@example.dk");

        var line = Assert.Single(records, record => record.Category == HandlerCategory);
        var flattened = string.Join(' ', line.Fields.Select(field => $"{field.Key}={field.Value}"));

        Assert.DoesNotContain("kunde@example.dk", flattened, StringComparison.Ordinal);
        Assert.DoesNotContain("chal_probe", flattened, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Does_not_leave_the_frameworks_own_error_line_behind()
    {
        var records = await ProbeAsync($"{PlatformTestHost.ErrorProbe}?code=unauthorized");

        Assert.DoesNotContain(records, record => record.Category == FrameworkCategory);
    }

    [Fact]
    public async Task Returns_the_same_envelope_in_development()
    {
        await using var host = await PlatformTestHost.StartAsync(environmentName: "Development");

        using var response = await host.Client.GetAsync(
            $"{PlatformTestHost.ThrowingProbe}?email=kunde@example.dk",
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(
            """{"error":{"code":"internal_error","message":"Internal server error"}}""",
            body);
    }

    /// <summary>
    /// The log lines one probe request produces, on Staging rather than <c>Test</c>,
    /// which silences logging outright.
    /// </summary>
    private static async Task<IReadOnlyCollection<CapturedLog>> ProbeAsync(string path)
    {
        var provider = new CapturingLoggerProvider();
        await using var host = await PlatformTestHost.StartAsync(
            environmentName: "Staging",
            configure: builder => builder.Logging.AddProvider(provider));

        using var response = await host.Client.GetAsync(path, TestContext.Current.CancellationToken);

        return provider.Records.ToList();
    }
}
