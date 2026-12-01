using FinoboPlatform.Api;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

/// <summary>Which levels reach a provider, per environment and per category, and the activity ids a line carries.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class LogLevelTests
{
    private const string OwnCategory = "FinoboPlatform.ContractTests.LevelProbe";

    private const string EntityFrameworkCategory = "Microsoft.EntityFrameworkCore.Database.Command";

    private const string DataProtectionCategory = "Microsoft.AspNetCore.DataProtection.KeyManagement.XmlKeyManager";

    private static readonly LogLevel[] ProbedLevels = [LogLevel.Debug, LogLevel.Information, LogLevel.Warning, LogLevel.Error];

    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    [InlineData("Production")]
    public async Task Writes_information_and_drops_debug_outside_the_test_environment(string environmentName)
    {
        var records = await LogEveryLevelAsync(environmentName, settings: null, OwnCategory);

        Assert.Equal([LogLevel.Information, LogLevel.Warning, LogLevel.Error], LevelsOf(records, OwnCategory));
    }

    [Fact]
    public async Task Writes_nothing_in_the_test_environment()
    {
        var records = await LogEveryLevelAsync(PlatformEnvironments.Test, settings: null, OwnCategory);

        Assert.Empty(LevelsOf(records, OwnCategory));
    }

    [Theory]
    [InlineData(EntityFrameworkCategory)]
    [InlineData("System.Net.Http.HttpClient.RaadtilboligTransport.ClientHandler")]
    [InlineData("Polly")]
    [InlineData("Sentry.AspNetCore.SentryMiddleware")]
    public async Task Raises_the_noisy_framework_categories_to_warning(string category)
    {
        var records = await LogEveryLevelAsync("Staging", settings: null, category);

        Assert.Equal([LogLevel.Warning, LogLevel.Error], LevelsOf(records, category));
    }

    [Fact]
    public async Task Raises_data_protection_to_error()
    {
        var records = await LogEveryLevelAsync("Staging", settings: null, DataProtectionCategory);

        Assert.Equal([LogLevel.Error], LevelsOf(records, DataProtectionCategory));
    }

    [Fact]
    public async Task Lets_configuration_open_debug_for_one_category()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Debug",
        };

        var records = await LogEveryLevelAsync("Staging", settings, EntityFrameworkCategory, OwnCategory);

        Assert.Equal(ProbedLevels, LevelsOf(records, EntityFrameworkCategory));
        Assert.Equal([LogLevel.Information, LogLevel.Warning, LogLevel.Error], LevelsOf(records, OwnCategory));
    }

    [Fact]
    public async Task Tracks_the_span_and_trace_ids_without_the_parent_id()
    {
        await using var host = await PlatformTestHost.StartAsync(environmentName: "Staging");

        var options = host.Services.GetRequiredService<IOptions<LoggerFactoryOptions>>().Value;

        Assert.Equal(ActivityTrackingOptions.SpanId | ActivityTrackingOptions.TraceId, options.ActivityTrackingOptions);
    }

    private static LogLevel[] LevelsOf(IEnumerable<CapturedLog> records, string category) =>
        records
            .Where(record => string.Equals(record.Category, category, StringComparison.Ordinal))
            .Select(record => record.Level)
            .ToArray();

    private static async Task<IReadOnlyCollection<CapturedLog>> LogEveryLevelAsync(
        string environmentName,
        IDictionary<string, string?>? settings,
        params string[] categories)
    {
        var provider = new CapturingLoggerProvider();
        await using var host = await PlatformTestHost.StartAsync(
            settings,
            environmentName,
            builder => builder.Logging.AddProvider(provider));

        var factory = host.Services.GetRequiredService<ILoggerFactory>();
        foreach (var logger in categories.Select(factory.CreateLogger))
        {
            foreach (var level in ProbedLevels)
            {
                logger.Log(level, default, "level probe", null, (state, _) => state);
            }
        }

        return provider.Records.ToList();
    }
}
