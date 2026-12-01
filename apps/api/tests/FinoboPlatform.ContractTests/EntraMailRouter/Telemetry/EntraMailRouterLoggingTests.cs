using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.EntraMailRouter.Telemetry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.Telemetry;

/// <summary>Which levels the router's logging setup lets through, per category.</summary>
public sealed class EntraMailRouterLoggingTests
{
    private const string DataProtectionCategory = "Microsoft.AspNetCore.DataProtection.KeyManagement.XmlKeyManager";

    [Fact]
    public async Task Raises_data_protection_to_error()
    {
        // Empty: the test folder holds the API's appsettings.json, whose own rule would pass this without the router's.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseTestServer();
        builder.AddEntraMailRouterLogging();
        var provider = new CapturingLoggerProvider();
        builder.Logging.AddProvider(provider);
        await using var app = builder.Build();

        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(DataProtectionCategory);
        foreach (var level in new[] { LogLevel.Warning, LogLevel.Error })
        {
            logger.Log(level, default, "level probe", null, (state, _) => state);
        }

        Assert.Equal(
            [LogLevel.Error],
            provider.Records.Where(record => record.Category == DataProtectionCategory).Select(record => record.Level));
    }
}
