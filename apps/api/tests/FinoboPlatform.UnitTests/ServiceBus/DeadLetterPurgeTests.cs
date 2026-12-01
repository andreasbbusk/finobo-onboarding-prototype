using System.Globalization;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Infrastructure.Jobs;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.UnitTests.Support;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.UnitTests.ServiceBus;

public sealed class DeadLetterPurgeTests
{
    private const string UploadQueueName = "sbq-hubspot-upload";

    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-19T03:00:00Z", CultureInfo.InvariantCulture);

    // Bounds a run the purge should finish, so one that never comes fails instead of hanging.
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(10);

    private readonly RecordingLogger<DeadLetterPurge> _logger = new();

    private readonly RecordingCronMonitor _monitor = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Completes_letters_past_retention_and_releases_the_first_younger_one_ending_the_run()
    {
        var queue = new ScriptedDeadLetterQueue(
            Letter(1, Now.AddDays(-45)),
            Letter(2, Now - DeadLetterPurge.Retention - TimeSpan.FromMinutes(1)),
            Letter(3, Now - DeadLetterPurge.Retention + TimeSpan.FromMinutes(1)),
            Letter(4, Now.AddDays(-40)));

        await Purge(queue, new FixedClock(Now)).PurgeAsync(Cancellation);

        Assert.Equal([1L, 2L], queue.Completed);
        Assert.Equal([3L], queue.Abandoned);
        Assert.Equal([4L], queue.Waiting);
        Assert.Equal((SubQueue.DeadLetter, ServiceBusReceiveMode.PeekLock), (queue.ReceiverOptions!.SubQueue, queue.ReceiverOptions.ReceiveMode));
        Assert.Equal(2, Assert.Single(_logger.Entries).Fields["Count"]);
    }

    [Fact]
    public async Task Each_queue_is_purged_on_its_own_name_and_one_failing_every_attempt_is_retried_after_30_s_1_min_and_2_min_and_fails_the_run()
    {
        var clock = new ManualClock(Now);
        var uploadQueue = new ScriptedDeadLetterQueue(new UnauthorizedAccessException("Listen claim required"));
        var invitationQueue = new ScriptedDeadLetterQueue(Letter(1, Now.AddDays(-45)));
        using var purge = new DeadLetterPurge(
            [new PurgeTarget(uploadQueue, UploadQueueName), new PurgeTarget(invitationQueue, "sbq-meeting-invitations")],
            _monitor,
            clock,
            _logger);

        await purge.StartAsync(Cancellation);
        await UntilAsync(() => invitationQueue.Completed.Count == 1);

        foreach (var retryDelay in JobRetryPlan.Delays)
        {
            await UntilAsync(() => clock.Armed.Contains(retryDelay));
            clock.Advance(retryDelay);
        }

        await UntilAsync(() => _monitor.Runs.Count == 1);
        await purge.StopAsync(Cancellation);

        Assert.False(Assert.Single(_monitor.Runs).Succeeded);
        Assert.Equal((UploadQueueName, "sbq-meeting-invitations"), (uploadQueue.QueueName, invitationQueue.QueueName));
        Assert.Equal([1L], invitationQueue.Completed);
        Assert.Equal([(LogLevel.Information, null)], Lines("sbq-meeting-invitations"));
        Assert.Equal([.. Enumerable.Range(1, JobRetry.Attempts).Select(attempt => (LogLevel.Warning, (int?)attempt))], Lines(UploadQueueName));

        // The Service Bus reason or the type only, never the message.
        Assert.All(_logger.Entries.Where(entry => entry.Level == LogLevel.Warning), entry => Assert.Equal(nameof(UnauthorizedAccessException), entry.Fields["Reason"]));
    }

    [Fact]
    public async Task An_empty_dead_letter_queue_purges_nothing()
    {
        var queue = new ScriptedDeadLetterQueue();

        await Purge(queue, new FixedClock(Now)).PurgeAsync(Cancellation);

        Assert.Empty(queue.Completed);
        Assert.Equal(0, Assert.Single(_logger.Entries).Fields["Count"]);
    }

    [Fact]
    public async Task A_queue_purged_on_a_retry_checks_in_ok()
    {
        var clock = new ManualClock(Now);
        var queue = new ScriptedDeadLetterQueue(new UnauthorizedAccessException("Listen claim required"));
        using var purge = Purge(queue, clock);

        await purge.StartAsync(Cancellation);
        await UntilAsync(() => clock.Armed.Contains(JobRetryPlan.Delays[0]));
        queue.Failure = null;
        clock.Advance(JobRetryPlan.Delays[0]);
        await UntilAsync(() => _monitor.Runs.Count == 1);
        await purge.StopAsync(Cancellation);

        Assert.True(Assert.Single(_monitor.Runs).Succeeded);
        Assert.Equal([(LogLevel.Warning, 1), (LogLevel.Information, null)], Lines(UploadQueueName));
    }

    [Fact]
    public async Task The_purged_count_includes_the_letters_an_attempt_completed_before_it_failed()
    {
        var clock = new ManualClock(Now);
        var firstReceive = new TaskCompletionSource();
        var secondReceive = new TaskCompletionSource();
        var queue = new ScriptedDeadLetterQueue(Letter(1, Now.AddDays(-45)), Letter(2, Now.AddDays(-44)), Letter(3, Now.AddDays(-43)))
        {
            Gate = firstReceive.Task,
        };

        // The first receive already waits on the first gate, so the second gate holds the next one until the failure is set.
        var purged = Purge(queue, clock).PurgeAsync(Cancellation);
        queue.Gate = secondReceive.Task;
        firstReceive.SetResult();
        await UntilAsync(() => queue.Completed.Count == 1);
        queue.Failure = new UnauthorizedAccessException("Listen claim required");
        secondReceive.SetResult();
        await UntilAsync(() => clock.Armed.Contains(JobRetryPlan.Delays[0]));
        queue.Failure = null;
        clock.Advance(JobRetryPlan.Delays[0]);

        Assert.True(await purged.WaitAsync(RunTimeout, Cancellation));
        Assert.Equal([1L, 2L, 3L], queue.Completed);
        Assert.Equal(3, _logger.Entries.Single(entry => entry.Level == LogLevel.Information).Fields["Count"]);
    }

    [Fact]
    public async Task Purges_at_start_and_again_each_interval()
    {
        var clock = new ManualClock(Now);
        var queue = new ScriptedDeadLetterQueue();
        using var purge = Purge(queue, clock);

        await purge.StartAsync(Cancellation);
        Assert.True(await queue.Closed.WaitAsync(RunTimeout, Cancellation));
        Assert.Equal([DeadLetterPurge.Schedule.Interval], clock.Armed);

        clock.Advance(DeadLetterPurge.Schedule.Interval);
        Assert.True(await queue.Closed.WaitAsync(RunTimeout, Cancellation));
        await UntilAsync(() => _monitor.Runs.Count == 2);
        await purge.StopAsync(Cancellation);

        Assert.All(_monitor.Runs, run => Assert.Equal((DeadLetterPurge.MonitorSlug, DeadLetterPurge.Schedule, true), run));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stop_during_an_attempt_or_a_wait_logs_no_failure_and_hands_the_monitor_the_stop(bool duringAttempt)
    {
        var clock = new ManualClock(Now);
        var queue = duringAttempt
            ? new ScriptedDeadLetterQueue { Gate = new TaskCompletionSource().Task }
            : new ScriptedDeadLetterQueue(new UnauthorizedAccessException("Listen claim required"));
        using var purge = Purge(queue, clock);

        await purge.StartAsync(Cancellation);
        await UntilAsync(() => duringAttempt ? queue.QueueName is not null : clock.Armed.Contains(JobRetryPlan.Delays[0]));
        await purge.StopAsync(Cancellation);

        Assert.Equal(duringAttempt ? [] : [(LogLevel.Warning, 1)], Lines(UploadQueueName));
        Assert.Equal((0, 1), (_monitor.Runs.Count, _monitor.Stopped));
    }

    // The SDK's default retry, four tries of 60 s and three waits of 60 s, written out so a changed default fails here.
    [Fact]
    public void A_runs_schedule_is_daily_with_two_hours_margin_and_covers_every_attempt_at_its_deadline()
    {
        Assert.Equal(
            ExpectedDailySchedule.With((4 * TimeSpan.FromMinutes(7)) + JobRetryPlan.TotalWait + TimeSpan.FromMinutes(1)),
            DeadLetterPurge.Schedule);
    }

    private static ServiceBusReceivedMessage Letter(long sequenceNumber, DateTimeOffset enqueuedTime) =>
        ServiceBusModelFactory.ServiceBusReceivedMessage(sequenceNumber: sequenceNumber, enqueuedTime: enqueuedTime);

    // The run has no hook, so a test polls for what shows it got there before it winds the clock.
    private static async Task UntilAsync(Func<bool> condition)
    {
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        guard.CancelAfter(RunTimeout);

        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), guard.Token);
        }
    }

    private (LogLevel, int?)[] Lines(string queueName) =>
        [.. _logger.Entries
            .Where(entry => (string?)entry.Fields["QueueName"] == queueName)
            .Select(entry => (entry.Level, (int?)entry.Fields.GetValueOrDefault("Attempt")))];

    private DeadLetterPurge Purge(ScriptedDeadLetterQueue queue, TimeProvider clock) =>
        new([new PurgeTarget(queue, UploadQueueName)], _monitor, clock, _logger);
}
