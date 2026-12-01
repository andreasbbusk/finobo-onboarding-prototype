using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.UnitTests.Support;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

public sealed class BankListRefreshTests
{
    /// <summary>04:59 in Copenhagen, a minute before the daily refresh.</summary>
    private static readonly DateTimeOffset MinuteBeforeRefresh = new(2026, 11, 3, 3, 59, 0, TimeSpan.Zero);

    /// <summary>Midday in Copenhagen, far from the daily refresh.</summary>
    private static readonly DateTimeOffset Midday = new(2026, 11, 3, 11, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan Window = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_caller_arriving_during_a_refresh_shares_it()
    {
        var gate = new TaskCompletionSource();
        var source = new ScriptedBankSource { Offered = [new BankOption("Danske Bank", "Danske Bank")], Gate = gate.Task };
        var banks = new ScriptedBankRepository();
        await using var services = Services(source, banks, new RecordingIssueReporter());
        using var refresh = Refresh(services, TimeProvider.System);

        var first = refresh.RefreshAsync();
        var second = refresh.RefreshAsync();
        gate.SetResult();

        Assert.Same(first, second);
        Assert.True(await first.WaitAsync(Window, Cancellation));
        Assert.Equal((1, 1), (source.Calls, banks.Replaces));
    }

    [Fact]
    public async Task A_caller_cancelled_during_a_refresh_leaves_it_running_for_the_others()
    {
        var gate = new TaskCompletionSource();
        var source = new ScriptedBankSource { Offered = [new BankOption("Danske Bank", "Danske Bank")], Gate = gate.Task };
        var banks = new ScriptedBankRepository();
        await using var services = Services(source, banks, new RecordingIssueReporter());
        using var refresh = Refresh(services, TimeProvider.System);
        var bankList = new BankListService(banks, refresh, TimeProvider.System);
        using var abandonedRequest = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);

        var first = bankList.ListAsync(abandonedRequest.Token);
        var second = bankList.ListAsync(Cancellation);
        await abandonedRequest.CancelAsync();
        gate.SetResult();

        Assert.Equal(["Danske Bank"], (await second).Banks.Select(bank => bank.Name));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Equal((1, 1), (source.Calls, banks.Replaces));
    }

    [Fact]
    public async Task The_daily_run_refreshes_at_05_00_Danish_time_and_waits_for_the_next_day()
    {
        var clock = new ManualClock(MinuteBeforeRefresh);
        var banks = new ScriptedBankRepository();
        var monitor = new RecordingCronMonitor();
        await using var services = Services(new ScriptedBankSource(), banks, new RecordingIssueReporter());
        using var refresh = Refresh(services, clock, monitor);

        await refresh.StartAsync(Cancellation);
        var firstWait = await ArmedAsync(clock, banks, replaces: 0);
        clock.Advance(TimeSpan.FromMinutes(1));
        var nextWait = await ArmedAsync(clock, banks, replaces: 1);
        await refresh.StopAsync(Cancellation);

        Assert.Equal(TimeSpan.FromMinutes(1), Assert.Single(firstWait));
        Assert.Equal(1, banks.Replaces);
        Assert.Equal(TimeSpan.FromDays(1), Assert.Single(nextWait));
        Assert.Equal([(BankListRefresh.MonitorSlug, BankListRefresh.Schedule, true)], monitor.Runs);
    }

    [Fact]
    public async Task Requests_within_an_hour_of_a_failure_neither_ask_HubSpot_nor_raise_an_issue()
    {
        var clock = new ManualClock(Midday);
        var source = new ScriptedBankSource { Failure = Unreachable() };
        var issues = new RecordingIssueReporter();
        await using var services = Services(source, new ScriptedBankRepository(), issues);
        using var refresh = Refresh(services, clock);

        for (var request = 0; request < 10; request++)
        {
            Assert.False(await refresh.RefreshAsync().WaitAsync(Window, Cancellation));
            clock.Advance(TimeSpan.FromMinutes(6));
        }

        Assert.Equal((1, 1), (source.Calls, issues.Captured.Count));

        // Ten requests six minutes apart leave the clock exactly an hour after the failure.
        Assert.False(await refresh.RefreshAsync().WaitAsync(Window, Cancellation));
        Assert.Equal((2, 2), (source.Calls, issues.Captured.Count));
    }

    [Fact]
    public async Task The_daily_run_tries_within_an_hour_of_a_failed_request()
    {
        var clock = new ManualClock(MinuteBeforeRefresh);
        var source = new ScriptedBankSource { Failure = Unreachable() };
        var banks = new ScriptedBankRepository();
        await using var services = Services(source, banks, new RecordingIssueReporter());
        using var refresh = Refresh(services, clock);

        Assert.False(await refresh.RefreshAsync().WaitAsync(Window, Cancellation));
        source.Failure = null;
        source.Offered = [new BankOption("Danske Bank", "Danske Bank")];
        await refresh.StartAsync(Cancellation);
        await ArmedAsync(clock, banks, replaces: 0);
        clock.Advance(TimeSpan.FromMinutes(1));
        await ArmedAsync(clock, banks, replaces: 1);
        await refresh.StopAsync(Cancellation);

        Assert.Equal((2, 1), (source.Calls, banks.Replaces));
    }

    [Fact]
    public async Task The_daily_run_failing_every_attempt_is_retried_after_30_s_1_min_and_2_min_then_raises_the_issue_once_and_checks_in_failed()
    {
        var clock = new ManualClock(MinuteBeforeRefresh);
        var source = new ScriptedBankSource { Failure = Unreachable() };
        var issues = new RecordingIssueReporter();
        var monitor = new RecordingCronMonitor();
        await using var services = Services(source, new ScriptedBankRepository(), issues);
        using var refresh = Refresh(services, clock, monitor);

        await StartAtRefreshTimeAsync(refresh, clock);

        foreach (var retryDelay in JobRetryPlan.Delays)
        {
            await UntilAsync(() => clock.Armed.Contains(retryDelay));
            Assert.Empty(issues.Captured);
            clock.Advance(retryDelay);
        }

        await UntilAsync(() => monitor.Runs.Count == 1);
        await refresh.StopAsync(Cancellation);

        Assert.Equal([(BankListRefresh.MonitorSlug, BankListRefresh.Schedule, false)], monitor.Runs);
        Assert.Equal((4, BankListRefresh.FailedIssue), (source.Calls, Assert.Single(issues.Captured).Message));
    }

    // Raising the issue on the last attempt throws, outside the refresh's own catch.
    [Fact]
    public async Task A_fault_outside_the_refresh_logs_its_type_checks_in_failed_and_the_daily_run_goes_on()
    {
        var clock = new ManualClock(MinuteBeforeRefresh);
        var banks = new ScriptedBankRepository();
        var issues = new RecordingIssueReporter { Failure = new InvalidOperationException("Sentry is unreachable") };
        var monitor = new RecordingCronMonitor();
        var logger = new RecordingLogger<BankListRefresh>();
        await using var services = Services(new ScriptedBankSource { Failure = Unreachable() }, banks, issues);
        using var refresh = Refresh(services, clock, monitor, logger);

        await StartAtRefreshTimeAsync(refresh, clock);

        foreach (var retryDelay in JobRetryPlan.Delays)
        {
            await UntilAsync(() => clock.Armed.Contains(retryDelay));
            clock.Advance(retryDelay);
        }

        await UntilAsync(() => monitor.Runs.Count == 1);
        var nextWait = await ArmedAsync(clock, banks, replaces: 0);
        await refresh.StopAsync(Cancellation);

        Assert.Equal([(BankListRefresh.MonitorSlug, BankListRefresh.Schedule, false)], monitor.Runs);
        var fault = Assert.Single(logger.Entries, entry => (string?)entry.Fields["Reason"] == nameof(InvalidOperationException));
        Assert.Equal(LogLevel.Warning, fault.Level);
        Assert.Equal(TimeSpan.FromDays(1) - JobRetryPlan.TotalWait, Assert.Single(nextWait));
    }

    [Fact]
    public async Task A_request_shares_the_daily_runs_attempt_but_never_waits_out_its_retry_and_is_not_retried()
    {
        var clock = new ManualClock(MinuteBeforeRefresh);
        var gate = new TaskCompletionSource();
        var source = new ScriptedBankSource { Failure = Unreachable(), Gate = gate.Task };
        var issues = new RecordingIssueReporter();
        var monitor = new RecordingCronMonitor();
        await using var services = Services(source, new ScriptedBankRepository(), issues);
        using var refresh = Refresh(services, clock, monitor);

        await StartAtRefreshTimeAsync(refresh, clock);
        await UntilAsync(() => source.Calls == 1);
        var sharing = refresh.RefreshAsync();
        gate.SetResult();
        await UntilAsync(() => clock.Armed.Contains(JobRetryPlan.Delays[0]));

        Assert.False(await sharing.WaitAsync(Window, Cancellation));
        Assert.False(await refresh.RefreshAsync().WaitAsync(Window, Cancellation));
        Assert.Equal(1, source.Calls);

        source.Failure = null;
        clock.Advance(JobRetryPlan.Delays[0]);
        await UntilAsync(() => monitor.Runs.Count == 1);
        await refresh.StopAsync(Cancellation);

        Assert.True(Assert.Single(monitor.Runs).Succeeded);
        Assert.Equal((2, 0), (source.Calls, issues.Captured.Count));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stop_during_an_attempt_or_a_wait_hands_the_monitor_the_stop_and_raises_no_issue(bool duringAttempt)
    {
        var clock = new ManualClock(MinuteBeforeRefresh);
        var gate = new TaskCompletionSource();
        var source = new ScriptedBankSource { Failure = Unreachable(), Gate = duringAttempt ? gate.Task : Task.CompletedTask };
        var issues = new RecordingIssueReporter();
        var monitor = new RecordingCronMonitor();
        await using var services = Services(source, new ScriptedBankRepository(), issues);
        using var refresh = Refresh(services, clock, monitor);

        await StartAtRefreshTimeAsync(refresh, clock);
        await UntilAsync(() => duringAttempt ? source.Calls == 1 : clock.Armed.Contains(JobRetryPlan.Delays[0]));
        await refresh.StopAsync(Cancellation);
        gate.SetResult();

        Assert.Equal((0, 1), (monitor.Runs.Count, monitor.Stopped));
        Assert.Empty(issues.Captured);
    }

    // HubSpot's 3 s read and Npgsql's 15 s connection wait and 30 s command timeout, written out so a changed default fails here.
    [Fact]
    public void The_daily_runs_schedule_covers_every_attempt_at_its_deadlines()
    {
        var attempt = TimeSpan.FromSeconds(3 + 15 + 30);

        Assert.Equal(
            ExpectedDailySchedule.With((4 * attempt) + JobRetryPlan.TotalWait + TimeSpan.FromMinutes(1)),
            BankListRefresh.Schedule);
    }

    private static HubSpotException Unreachable() => new("properties.get", HubSpotFailureKind.Timeout);

    // The run starts on its own thread, so its wait is armed some time after StartAsync returns.
    private static Task<IReadOnlyList<TimeSpan>> ArmedAsync(ManualClock clock, ScriptedBankRepository banks, int replaces) =>
        Polling.UntilAsync(
            () => Task.FromResult(clock.Armed),
            armed => armed.Count == 1 && banks.Replaces == replaces,
            Window,
            Interval,
            Cancellation);

    private static async Task StartAtRefreshTimeAsync(BankListRefresh refresh, ManualClock clock)
    {
        await refresh.StartAsync(Cancellation);
        await UntilAsync(() => clock.Armed.Contains(TimeSpan.FromMinutes(1)));
        clock.Advance(TimeSpan.FromMinutes(1));
    }

    private static async Task UntilAsync(Func<bool> condition) =>
        Assert.True(await Polling.UntilAsync(() => Task.FromResult(condition()), satisfied => satisfied, Window, Interval, Cancellation));

    private static ServiceProvider Services(ScriptedBankSource source, ScriptedBankRepository banks, RecordingIssueReporter issues) =>
        new ServiceCollection()
            .AddSingleton<IBankSource>(source)
            .AddSingleton<IBankRepository>(banks)
            .AddSingleton<IIssueReporter>(issues)
            .BuildServiceProvider();

    private static BankListRefresh Refresh(
        ServiceProvider services,
        TimeProvider clock,
        RecordingCronMonitor? monitor = null,
        RecordingLogger<BankListRefresh>? logger = null) =>
        new(
            services.GetRequiredService<IServiceScopeFactory>(),
            clock,
            monitor ?? new RecordingCronMonitor(),
            logger ?? new RecordingLogger<BankListRefresh>());
}
