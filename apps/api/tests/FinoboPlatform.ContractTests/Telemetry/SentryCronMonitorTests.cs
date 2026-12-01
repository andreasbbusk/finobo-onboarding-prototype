using FinoboPlatform.Api;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Telemetry;

[Collection(PlatformHostSuite.Name)]
public sealed class SentryCronMonitorTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    private const string Slug = "probe-job";

    [Theory]
    [InlineData("Staging", true, "ok")]
    [InlineData("Production", false, "error")]
    public async Task The_bank_list_run_checks_in_as_started_on_its_daily_schedule_then_as_its_outcome(
        string environmentName,
        bool succeeded,
        string outcome)
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartAsync(environmentName, transport);

        await MonitorAsync(host, BankListRefresh.Schedule, () => Task.FromResult(succeeded));

        var checkIns = transport.Items("check_in");
        Assert.Equal(["in_progress", outcome], checkIns.Select(checkIn => checkIn.GetProperty("status").GetString()));
        Assert.Equal(checkIns[0].GetProperty("check_in_id").GetString(), checkIns[1].GetProperty("check_in_id").GetString());
        Assert.Equal(
            """{"schedule":{"type":"interval","value":1,"unit":"day"},"checkin_margin":120,"max_runtime":8}""",
            checkIns[0].GetProperty("monitor_config").GetRawText());
    }

    [Fact]
    public async Task The_free_times_refresh_checks_in_on_its_quarter_hour_schedule()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartAsync("Production", transport);

        await MonitorAsync(host, MeetingFreeTimesRefresh.Schedule, () => Task.FromResult(true));

        // The runtime grows with the horizon, and a part of a minute rounds up so the limit never lands under it.
        var maxRuntime = (int)Math.Ceiling(MeetingFreeTimesRefresh.Schedule.MaxRuntime.TotalMinutes);
        Assert.Equal(
            $$"""{"schedule":{"type":"interval","value":15,"unit":"minute"},"checkin_margin":5,"max_runtime":{{maxRuntime}}}""",
            transport.Items("check_in")[0].GetProperty("monitor_config").GetRawText());
    }

    // A deploy or restart stops a run mid-way; left open, its check-in would be reported timed out.
    [Fact]
    public async Task A_run_the_stop_cancels_checks_in_ok_with_its_duration_and_its_cancellation_goes_on()
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartAsync("Production", transport);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Services.GetRequiredService<ICronMonitor>()
            .MonitorRunAsync(Slug, BankListRefresh.Schedule, () => Task.FromCanceled<bool>(stop.Token), stop.Token));
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        var checkIns = transport.Items("check_in");
        Assert.Equal(["in_progress", "ok"], checkIns.Select(checkIn => checkIn.GetProperty("status").GetString()));
        Assert.True(checkIns[1].TryGetProperty("duration", out _));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData(PlatformEnvironments.Test)]
    public async Task Elsewhere_the_job_runs_without_a_check_in(string environmentName)
    {
        var transport = new CapturingSentryTransport();
        await using var host = await StartAsync(environmentName, transport);
        var ran = false;

        await MonitorAsync(host, BankListRefresh.Schedule, () => Task.FromResult(ran = true));

        Assert.True(ran);
        Assert.Empty(transport.Envelopes("check_in"));
    }

    private static async Task MonitorAsync(PlatformTestHost host, CronSchedule schedule, Func<Task<bool>> run)
    {
        await host.Services.GetRequiredService<ICronMonitor>().MonitorRunAsync(Slug, schedule, run, TestContext.Current.CancellationToken);
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));
    }

    private static Task<PlatformTestHost> StartAsync(string environmentName, CapturingSentryTransport transport) =>
        PlatformTestHost.StartAsync(
            environmentName: environmentName,
            configure: builder =>
            {
                builder.Services.AddPlatformCronMonitoring();
                builder.Services.Configure<SentryAspNetCoreOptions>(options =>
                {
                    options.Dsn = TestDsn;
                    options.Transport = transport;
                    options.AutoSessionTracking = false;
                });
            });
}
