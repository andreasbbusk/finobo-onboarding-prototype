using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.UnitTests.Support;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

public sealed class UnclaimedCasePurgeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 3, 0, 0, TimeSpan.Zero);

    private readonly ManualClock _clock = new(Now);

    private readonly ScriptedOnboardingRepository _cases = new() { FailsAt = OnboardingWrite.UnclaimedCases };

    private readonly RecordingIssueReporter _issues = new();

    private readonly RecordingCronMonitor _monitor = new();

    private readonly RecordingLogger<UnclaimedCasePurge> _logger = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_run_failing_every_attempt_is_retried_after_30_s_1_min_and_2_min_then_reports_the_issue_once_and_checks_in_failed()
    {
        await using var services = Services();
        using var purge = Purge(services);

        await purge.StartAsync(Cancellation);

        foreach (var retryDelay in JobRetryPlan.Delays)
        {
            await UntilAsync(() => _clock.Armed.Contains(retryDelay));
            Assert.Empty(_issues.Captured);
            _clock.Advance(retryDelay);
        }

        await UntilAsync(() => _monitor.Runs.Count == 1);
        await purge.StopAsync(Cancellation);

        Assert.Equal([(UnclaimedCasePurge.MonitorSlug, UnclaimedCasePurge.Schedule, false)], _monitor.Runs);
        var issue = Assert.Single(_issues.Captured);
        Assert.Equal((IssueLevel.Error, UnclaimedCasePurge.FailedIssue), (issue.Level, issue.Message));
        Assert.Equal(
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["reason"] = nameof(InternalErrorException) },
            issue.Context);
        Assert.Equal(
            [(LogLevel.Warning, 1), (LogLevel.Warning, 2), (LogLevel.Warning, 3), (LogLevel.Warning, 4)],
            _logger.Entries.Select(entry => (entry.Level, (int)entry.Fields["Attempt"]!)));
    }

    [Fact]
    public async Task A_run_purged_on_a_retry_checks_in_ok_and_reports_no_issue()
    {
        await using var services = Services();
        using var purge = Purge(services);

        await purge.StartAsync(Cancellation);
        await UntilAsync(() => _clock.Armed.Contains(JobRetryPlan.Delays[0]));
        _cases.FailsAt = null;
        _clock.Advance(JobRetryPlan.Delays[0]);
        await UntilAsync(() => _monitor.Runs.Count == 1);
        await purge.StopAsync(Cancellation);

        Assert.True(Assert.Single(_monitor.Runs).Succeeded);
        Assert.Empty(_issues.Captured);
        Assert.Equal([LogLevel.Warning, LogLevel.Information], _logger.Entries.Select(entry => entry.Level));
    }

    // The held delete fails after the stop, as a database call the stop cancels does.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stop_during_an_attempt_or_a_wait_logs_no_failure_and_hands_the_monitor_the_stop(bool duringAttempt)
    {
        var gate = new TaskCompletionSource();
        _cases.UnclaimedCasesGate = duringAttempt ? gate.Task : Task.CompletedTask;
        await using var services = Services();
        using var purge = Purge(services);

        await purge.StartAsync(Cancellation);
        await UntilAsync(() => duringAttempt ? _cases.Calls.Count == 1 : _clock.Armed.Contains(JobRetryPlan.Delays[0]));
        var stopping = purge.StopAsync(Cancellation);
        gate.SetResult();
        await stopping;

        Assert.Equal(duringAttempt ? 0 : 1, _logger.Entries.Count);
        Assert.Empty(_issues.Captured);
        Assert.Equal((0, 1), (_monitor.Runs.Count, _monitor.Stopped));
    }

    // Npgsql's 15 s connection wait and 30 s command timeout, written out so a changed default fails here.
    [Fact]
    public void A_runs_schedule_is_daily_with_two_hours_margin_and_covers_every_attempt_at_its_deadline()
    {
        var attempt = TimeSpan.FromSeconds(15 + 30);

        Assert.Equal(
            ExpectedDailySchedule.With((4 * attempt) + JobRetryPlan.TotalWait + TimeSpan.FromMinutes(1)),
            UnclaimedCasePurge.Schedule);
    }

    private static async Task UntilAsync(Func<bool> condition) =>
        Assert.True(await Polling.UntilAsync(
            () => Task.FromResult(condition()),
            satisfied => satisfied,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromMilliseconds(10),
            Cancellation));

    private ServiceProvider Services() =>
        new ServiceCollection()
            .AddSingleton<IOnboardingRepository>(_cases)
            .AddSingleton<IIssueReporter>(_issues)
            .BuildServiceProvider();

    private UnclaimedCasePurge Purge(ServiceProvider services) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), _clock, _monitor, _logger);
}
