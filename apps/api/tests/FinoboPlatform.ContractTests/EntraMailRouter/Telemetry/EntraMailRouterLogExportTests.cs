using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.Telemetry;

/// <summary>The router's log lines go to Sentry through the same scrubbing export as the API's, named as the router.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed partial class EntraMailRouterLogExportTests
{
    [Fact]
    public async Task Exports_its_log_lines_as_the_router()
    {
        using var receiver = OtlpReceiver.Start();
        var host = await EntraMailRouterHost.StartAsync(configure: builder =>
            builder.Services.Configure<SentryAspNetCoreOptions>(options =>
            {
                options.Dsn = receiver.Dsn;
                options.Transport = new CapturingSentryTransport();
                options.AutoSessionTracking = false;
            }));

        // Stopping the host flushes the batch.
        await using (host)
        {
            var logger = host.Services.GetRequiredService<ILogger<EntraMailRouterLogExportTests>>();
            LogMarker(logger);
        }

        Assert.Contains(receiver.Logs, line => line.Body == "Marker");
        Assert.All(receiver.LogResources, resource => Assert.Equal("entra-mail-router", resource["service.name"]));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Marker")]
    private static partial void LogMarker(ILogger logger);
}
