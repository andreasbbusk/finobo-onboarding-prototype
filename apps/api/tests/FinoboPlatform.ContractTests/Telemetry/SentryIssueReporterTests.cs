using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

// Builds a host, and building one replaces the Sentry SDK's process-global hub.
[Collection(PlatformHostSuite.Name)]
public sealed class SentryIssueReporterTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    private const string Title = "Probe issue";

    [Fact]
    public async Task Two_captures_of_one_title_from_different_stacks_both_carry_the_title_as_their_fingerprint()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await PlatformTestHost.StartAsync(configure: builder =>
            builder.Services.Configure<SentryAspNetCoreOptions>(options =>
            {
                options.Dsn = TestDsn;
                options.Transport = transport;
                options.AutoSessionTracking = false;
            }));
        var hub = host.Services.GetRequiredService<IHub>();
        var issues = new SentryIssueReporter(hub);

        issues.CaptureWarning(Title);
        await Task.Run(() => issues.CaptureError(Title), TestContext.Current.CancellationToken);
        await hub.FlushAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(
            [$"""["{Title}"]""", $"""["{Title}"]"""],
            transport.Items("event").Select(issue => issue.GetProperty("fingerprint").GetRawText()));
    }
}
