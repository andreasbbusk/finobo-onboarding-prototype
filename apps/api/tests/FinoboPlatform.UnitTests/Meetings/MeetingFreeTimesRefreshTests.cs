using System.Globalization;
using System.Net;
using System.Text;
using FinoboPlatform.Core;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.UnitTests.Support;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Microsoft.Kiota.Abstractions.Authentication;
using Xunit;

namespace FinoboPlatform.UnitTests.Meetings;

/// <summary>The run that keeps every month the calendar can show in the scheduler's cache, through Graph's middleware over a scripted socket.</summary>
public sealed class MeetingFreeTimesRefreshTests
{
    private const string GroupId = "8f6c1e52-3a4b-4c7d-9e0f-112233445566";

    private const string LouiseId = "0b1c2d3e-0000-4000-8000-000000000002";

    private const string MetteId = "0b1c2d3e-0000-4000-8000-000000000003";

    private const string ProxyFailedCode = "5016";

    private const string ProxyFailedMessage = "Proxy request failed for louise@finobo.dk";

    private const string Members = $$"""
        {"value":[
          {"@odata.type":"#microsoft.graph.user","id":"0b1c2d3e-0000-4000-8000-000000000001","givenName":"Dennis","mail":"dennis@finobo.dk"},
          {"@odata.type":"#microsoft.graph.user","id":"{{LouiseId}}","givenName":"Louise","mail":"louise@finobo.dk"},
          {"@odata.type":"#microsoft.graph.user","id":"{{MetteId}}","givenName":"Mette","mail":"mette@finobo.dk"}
        ]}
        """;

    private const string Answered =
        """{"value":[{"scheduleId":"dennis@finobo.dk","availabilityView":"0"},{"scheduleId":"louise@finobo.dk","availabilityView":"0"},{"scheduleId":"mette@finobo.dk","availabilityView":"0"}]}""";

    // Louise's calendar is missing, so the read is kept but tried again.
    private const string LouiseMissing =
        """{"value":[{"scheduleId":"dennis@finobo.dk","availabilityView":"0"},{"scheduleId":"mette@finobo.dk","availabilityView":"0"}]}""";

    private const string LouiseInErrorAndMetteMissing = $$$"""
        {"value":[
          {"scheduleId":"dennis@finobo.dk","availabilityView":"0"},
          {"scheduleId":"louise@finobo.dk","availabilityView":"0","error":{"responseCode":"{{{ProxyFailedCode}}}","message":"{{{ProxyFailedMessage}}}"}}
        ]}
        """;

    private const string LouiseInError = $$$"""
        {"value":[
          {"scheduleId":"dennis@finobo.dk","availabilityView":"0"},
          {"scheduleId":"louise@finobo.dk","availabilityView":"0","error":{"responseCode":"{{{ProxyFailedCode}}}","message":"{{{ProxyFailedMessage}}}"}},
          {"scheduleId":"mette@finobo.dk","availabilityView":"0"}
        ]}
        """;

    private const string LouiseInErrorWithoutCode = $$$"""
        {"value":[
          {"scheduleId":"dennis@finobo.dk","availabilityView":"0"},
          {"scheduleId":"louise@finobo.dk","availabilityView":"0","error":{"message":"{{{ProxyFailedMessage}}}"}},
          {"scheduleId":"mette@finobo.dk","availabilityView":"0"}
        ]}
        """;

    // Friday 23 October 2026 at 08:00.
    private static readonly DateTimeOffset Now = new(2026, 10, 23, 8, 0, 0, TimeSpan.FromHours(2));

    private static readonly IReadOnlyList<DateOnly> Months = MeetingSlotsService.MonthsWithSlotsLeft(Now);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Refreshes_at_start_and_again_each_interval_reading_every_month_past_its_kept_entry()
    {
        var clock = new ManualClock(Now);
        var monitor = new RecordingCronMonitor();
        using var socket = Graph(_ => Answered);
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        using var refresh = Refresh(Scheduler(http, clock), clock, monitor);

        await refresh.StartAsync(Cancellation);
        await UntilAsync(() => monitor.Runs.Count == 1);
        Assert.Equal([MeetingFreeTimesRefresh.Interval], clock.Armed);

        clock.Advance(MeetingFreeTimesRefresh.Interval);
        await UntilAsync(() => monitor.Runs.Count == 2);
        await refresh.StopAsync(Cancellation);

        // The second run reads every month again, though the first run's reads are still kept.
        Assert.Equal(2 * Months.Count, FreeBusyReads(socket));
        Assert.All(monitor.Runs, run => Assert.Equal((MeetingFreeTimesRefresh.MonitorSlug, MeetingFreeTimesRefresh.Schedule, true), run));
    }

    [Fact]
    public async Task A_run_replaces_a_kept_month_and_leaves_every_month_for_requests_to_read_from_memory()
    {
        var clock = new ManualClock(Now);
        var monitor = new RecordingCronMonitor();
        using var socket = Graph(_ => Answered);
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        var scheduler = Scheduler(http, clock);
        var kept = await scheduler.GetFreeTimesAsync(Months[0], Cancellation);
        using var refresh = Refresh(scheduler, clock, monitor);

        await refresh.StartAsync(Cancellation);
        await UntilAsync(() => monitor.Runs.Count == 1);
        await refresh.StopAsync(Cancellation);

        Assert.NotSame(kept, await scheduler.GetFreeTimesAsync(Months[0], Cancellation));

        await ReadEveryMonthAsync(scheduler);

        Assert.Equal(1 + Months.Count, FreeBusyReads(socket));
    }

    // Every month fails on its own, so each waits out each delay at the same time as the others.
    [Fact]
    public async Task A_month_failing_every_attempt_is_retried_after_30_s_1_min_and_2_min_and_the_run_checks_in_failed()
    {
        var clock = new ManualClock(Now);
        var monitor = new RecordingCronMonitor();
        var logger = new RecordingLogger<MeetingFreeTimesRefresh>();
        var issues = new RecordingIssueReporter();
        using var socket = new HoldingSocket(_ => DirectoryStub.Response(HttpStatusCode.Forbidden));
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        using var refresh = Refresh(Scheduler(http, clock), clock, monitor, logger, issues);

        await RunEveryAttemptAsync(refresh, clock, monitor);

        Assert.False(Assert.Single(monitor.Runs).Succeeded);
        Assert.Empty(issues.Captured);
        var months = logger.Entries.GroupBy(entry => entry.Fields["Month"]).ToList();
        Assert.Equal(Months.Count, months.Count);
        Assert.All(months, month => Assert.Equal(
            [(1, LogLevel.Warning), (2, LogLevel.Warning), (3, LogLevel.Warning), (4, LogLevel.Error)],
            month.Select(entry => ((int)entry.Fields["Attempt"]!, entry.Level))));

        Assert.All(
            logger.Entries,
            entry => Assert.Equal($"Graph failed with status 403 and code {DirectoryStub.RefusalCode}, saying \"{DirectoryStub.RefusalMessage}\"; Graph answered 403", entry.Fields["Reason"]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_month_answered_without_every_calendar_on_every_attempt_is_kept_and_the_run_raises_one_issue_naming_only_the_consultants_whose_fault_is_ours(
        bool metteMissingToo)
    {
        var clock = new ManualClock(Now);
        var monitor = new RecordingCronMonitor();
        var logger = new RecordingLogger<MeetingFreeTimesRefresh>();
        var issues = new RecordingIssueReporter();
        using var socket = Graph(_ => metteMissingToo ? LouiseInErrorAndMetteMissing : LouiseMissing);
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        var scheduler = Scheduler(http, clock);
        using var refresh = Refresh(scheduler, clock, monitor, logger, issues);

        await RunEveryAttemptAsync(refresh, clock, monitor);
        await ReadEveryMonthAsync(scheduler);

        // Each month is retried, with a warning per retry and no error, since its last attempt was kept, and a request reads it from memory.
        Assert.True(Assert.Single(monitor.Runs).Succeeded);
        Assert.Equal((JobRetryPlan.Delays.Count + 1) * Months.Count, FreeBusyReads(socket));
        Assert.Equal(JobRetryPlan.Delays.Count * Months.Count, logger.Entries.Count);
        Assert.All(logger.Entries, entry => Assert.Equal(
            (LogLevel.Warning, (object?)MeetingFreeTimesRefresh.NotEveryCalendarAnswered), (entry.Level, entry.Fields["Reason"])));

        // Every month left the same consultants unanswered, and the run names each once in one issue, Louise only when hers is missing.
        var issue = Assert.Single(issues.Captured);
        Assert.Equal((true, MeetingFreeTimesRefresh.UnansweredCalendarIssue), (issue.IsError, issue.Message));
        Assert.Equal([(Guid.Parse(metteMissingToo ? MetteId : LouiseId), GraphMeetingScheduler.NoEntry)], NamedConsultants(issue));
    }

    // Louise's calendar is in error on every attempt, with Graph's code or none.
    [Theory]
    [InlineData(LouiseInError)]
    [InlineData(LouiseInErrorWithoutCode)]
    public async Task A_month_kept_with_a_calendar_graph_answered_in_error_raises_no_issue(string schedule)
    {
        var clock = new ManualClock(Now);
        var monitor = new RecordingCronMonitor();
        var issues = new RecordingIssueReporter();
        using var socket = Graph(_ => schedule);
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        var scheduler = Scheduler(http, clock);
        using var refresh = Refresh(scheduler, clock, monitor, issues: issues);

        await RunEveryAttemptAsync(refresh, clock, monitor);
        await ReadEveryMonthAsync(scheduler);

        Assert.True(Assert.Single(monitor.Runs).Succeeded);
        Assert.Equal((JobRetryPlan.Delays.Count + 1) * Months.Count, FreeBusyReads(socket));
        Assert.Empty(issues.Captured);
    }

    // Every month's answers lack Louise's calendar until the last, which answers no calendar at all.
    [Fact]
    public async Task A_month_kept_without_every_calendar_then_failing_its_last_attempt_checks_in_ok_with_a_warning_names_the_unanswered_and_stays_kept()
    {
        var clock = new ManualClock(Now);
        var monitor = new RecordingCronMonitor();
        var logger = new RecordingLogger<MeetingFreeTimesRefresh>();
        var issues = new RecordingIssueReporter();
        using var socket = Graph(read => read < JobRetryPlan.Delays.Count * Months.Count ? LouiseMissing : """{"value":[]}""");
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        var scheduler = Scheduler(http, clock);
        using var refresh = Refresh(scheduler, clock, monitor, logger, issues);

        await RunEveryAttemptAsync(refresh, clock, monitor);
        await ReadEveryMonthAsync(scheduler);

        Assert.True(Assert.Single(monitor.Runs).Succeeded);
        var months = logger.Entries.GroupBy(entry => entry.Fields["Month"]).ToList();
        Assert.Equal(Months.Count, months.Count);
        Assert.All(months, month => Assert.Equal(
            [(1, LogLevel.Warning), (2, LogLevel.Warning), (3, LogLevel.Warning), (4, LogLevel.Warning)],
            month.Select(entry => ((int)entry.Fields["Attempt"]!, entry.Level))));
        Assert.Equal([(Guid.Parse(LouiseId), GraphMeetingScheduler.NoEntry)], NamedConsultants(Assert.Single(issues.Captured)));
        Assert.Equal((JobRetryPlan.Delays.Count + 1) * Months.Count, FreeBusyReads(socket));
    }

    // The first month has Louise in error with Graph's message and misses Mette, the second misses Louise, and the rest answer no calendar, on every attempt.
    [Fact]
    public async Task A_run_with_one_month_kept_without_every_calendar_and_another_failing_fails_and_still_names_the_unanswered_in_one_issue()
    {
        var clock = new ManualClock(Now);
        var monitor = new RecordingCronMonitor();
        var logger = new RecordingLogger<MeetingFreeTimesRefresh>();
        var issues = new RecordingIssueReporter();
        using var socket = GraphByMonth(month =>
            month == Months[0] ? LouiseInErrorAndMetteMissing : month == Months[1] ? LouiseMissing : """{"value":[]}""");
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        using var refresh = Refresh(Scheduler(http, clock), clock, monitor, logger, issues);

        await RunEveryAttemptAsync(refresh, clock, monitor);

        Assert.False(Assert.Single(monitor.Runs).Succeeded);
        Assert.Equal(
            [.. Months.Skip(2).Select(month => month.ToString("yyyy-MM", CultureInfo.InvariantCulture))],
            logger.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Fields["Month"]));

        // Louise is named for the second month's missing calendar, though the first already had her in Graph's code.
        Assert.Equal(
            [(Guid.Parse(MetteId), GraphMeetingScheduler.NoEntry), (Guid.Parse(LouiseId), GraphMeetingScheduler.NoEntry)],
            NamedConsultants(Assert.Single(issues.Captured)));
    }

    [Fact]
    public async Task A_month_answered_without_every_calendar_and_complete_on_a_retry_is_the_only_one_read_again_and_raises_no_issue()
    {
        var clock = new ManualClock(Now);
        var monitor = new RecordingCronMonitor();
        var logger = new RecordingLogger<MeetingFreeTimesRefresh>();
        var issues = new RecordingIssueReporter();
        using var socket = Graph(read => read == 0 ? LouiseMissing : Answered);
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        using var refresh = Refresh(Scheduler(http, clock), clock, monitor, logger, issues);

        await refresh.StartAsync(Cancellation);

        // Every month's read has ended, so winding the clock fires no read's deadline, only the interval and the one wait are armed.
        await UntilAsync(() => FreeBusyReads(socket) == Months.Count
            && clock.Armed.Count == 2
            && clock.Armed.Contains(JobRetryPlan.Delays[0]));
        clock.Advance(JobRetryPlan.Delays[0]);
        await UntilAsync(() => monitor.Runs.Count == 1);
        await refresh.StopAsync(Cancellation);

        Assert.True(Assert.Single(monitor.Runs).Succeeded);
        Assert.Equal(Months.Count + 1, FreeBusyReads(socket));
        var warning = Assert.Single(logger.Entries);
        Assert.Equal(
            (LogLevel.Warning, 1, MeetingFreeTimesRefresh.NotEveryCalendarAnswered),
            (warning.Level, warning.Fields["Attempt"], warning.Fields["Reason"]));
        Assert.Empty(issues.Captured);
    }

    // Stopped while the first reads the slots allow are held, or while every month waits to retry after failing once.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_stop_during_a_read_or_a_wait_logs_no_failed_attempt_and_hands_the_monitor_the_stop(bool duringRead)
    {
        var clock = new ManualClock(Now);
        var monitor = new RecordingCronMonitor();
        var logger = new RecordingLogger<MeetingFreeTimesRefresh>();
        var issues = new RecordingIssueReporter();
        using var socket = duringRead ? new HoldingSocket() : new HoldingSocket(_ => DirectoryStub.Response(HttpStatusCode.Forbidden));
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        using var refresh = Refresh(Scheduler(http, clock), clock, monitor, logger, issues);

        await refresh.StartAsync(Cancellation);
        await UntilAsync(() => duringRead
            ? socket.MostHeld == Math.Min(Months.Count, MailboxQueueHandler.Limit - 1)
            : clock.Armed.Count(armed => armed == JobRetryPlan.Delays[0]) == Months.Count);
        await refresh.StopAsync(Cancellation);

        int[] firstAttempts = duringRead ? [] : [.. Months.Select(_ => 1)];
        Assert.Equal(firstAttempts, logger.Entries.Select(entry => (int)entry.Fields["Attempt"]!));
        Assert.Equal((0, 1), (monitor.Runs.Count, monitor.Stopped));
        Assert.Empty(issues.Captured);
    }

    // The host stops the moment the first read ends, as its answer comes back without every calendar or as a failure.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_read_ending_as_the_host_stops_logs_no_failure_and_hands_the_monitor_the_stop(bool answered)
    {
        var clock = new ManualClock(Now);
        var schedulerClock = new StopAfterFirstReadClock();
        var monitor = new RecordingCronMonitor();
        var logger = new RecordingLogger<MeetingFreeTimesRefresh>();
        var issues = new RecordingIssueReporter();
        using var socket = answered ? Graph(_ => LouiseMissing) : new HoldingSocket(_ => DirectoryStub.Response(HttpStatusCode.Forbidden));
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        using var refresh = Refresh(Scheduler(http, schedulerClock), clock, monitor, logger, issues);
        schedulerClock.Stop = () => refresh.StopAsync(Cancellation);

        await refresh.StartAsync(Cancellation);
        await UntilAsync(() => schedulerClock.Stopping is not null);
        await schedulerClock.Stopping!;

        Assert.Empty(logger.Entries);
        Assert.Equal((0, 1), (monitor.Runs.Count, monitor.Stopped));
        Assert.Empty(issues.Captured);
    }

    // More months than the refresh's share of the mailbox queue, every read held until released.
    [Fact]
    public async Task More_months_than_its_share_of_the_mailbox_queue_never_have_more_reads_in_flight_than_that_share()
    {
        var clock = new ManualClock(Now);
        using var socket = new HoldingSocket();
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        using var refresh = Refresh(Scheduler(http, clock), clock, new RecordingCronMonitor());
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        DateOnly[] months = [.. Enumerable.Range(0, MailboxQueueHandler.Limit + 1).Select(offset => Months[0].AddMonths(offset))];

        var run = refresh.RefreshAsync(months, stop.Token);
        await UntilAsync(() => socket.MostHeld >= MailboxQueueHandler.Limit - 1);
        socket.Release();
        await UntilAsync(() => socket.Paths.Count == months.Length);
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Equal(MailboxQueueHandler.Limit - 1, socket.MostHeld);
    }

    // A run kept every month at once; the next starts an interval later and may take its whole runtime to replace them.
    [Fact]
    public async Task A_month_a_run_kept_is_answered_from_memory_until_the_next_run_has_used_its_whole_runtime()
    {
        var clock = new ManualClock(Now);
        using var socket = Graph(_ => Answered);
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        var scheduler = Scheduler(http, clock);
        using var refresh = Refresh(scheduler, clock, new RecordingCronMonitor());

        Assert.True(await refresh.RefreshAsync(Months, Cancellation));
        clock.Advance(MeetingFreeTimesRefresh.Interval + MeetingFreeTimesRefresh.Schedule.MaxRuntime - TimeSpan.FromSeconds(1));

        foreach (var month in Months)
        {
            await scheduler.GetFreeTimesAsync(month, Cancellation);
        }

        Assert.Equal(Months.Count, FreeBusyReads(socket));
    }

    // Every read of every month a request can read at its deadline, end to end, one set of the retry waits, and a minute
    // to spare.
    [Fact]
    public void A_runs_limit_covers_every_month_to_the_horizon_failing_each_attempt_at_its_read_deadline()
    {
        var worstCase = ((MeetingHours.HorizonMonths + 1) * 4 * Timeouts.GraphMeetingRead) + JobRetryPlan.TotalWait;

        Assert.Equal(worstCase + TimeSpan.FromMinutes(1), MeetingFreeTimesRefresh.Schedule.MaxRuntime);
    }

    /// <summary>The members, and the nth free/busy, counted across the months read at once, answered with <paramref name="schedule"/>(n).</summary>
    private static HoldingSocket Graph(Func<int, string> schedule)
    {
        var freeBusyReads = -1;

        return new(request => Json(request.RequestUri!.AbsolutePath.EndsWith("/members", StringComparison.Ordinal)
            ? Members
            : schedule(Interlocked.Increment(ref freeBusyReads))));
    }

    /// <summary>The members, and each free/busy answered with <paramref name="schedule"/> of the month its window starts in.</summary>
    private static HoldingSocket GraphByMonth(Func<DateOnly, string> schedule) =>
        new(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/members", StringComparison.Ordinal))
            {
                return Json(Members);
            }

            using var body = new StreamReader(request.Content!.ReadAsStream());
            var freeBusy = body.ReadToEnd();

            // A window starts on the 1st of its month, and only its start falls on a 1st.
            return Json(schedule(Months.Single(month => freeBusy.Contains(
                $"\"{month.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}T", StringComparison.Ordinal))));
        });

    /// <summary>Each consultant <paramref name="issue"/> names, by id and reason.</summary>
    private static IEnumerable<(object?, object?)> NamedConsultants(RecordingIssueReporter.CapturedIssue issue) =>
        Assert.IsAssignableFrom<IEnumerable<IReadOnlyDictionary<string, object?>>>(issue.Context![MeetingFreeTimesRefresh.ConsultantsKey])
            .Select(consultant => (consultant["consultantId"], consultant["reason"]));

    private static int FreeBusyReads(HoldingSocket socket) => socket.Paths.Count(path => path.EndsWith("/getSchedule", StringComparison.Ordinal));

    private static GraphMeetingScheduler Scheduler(HttpClient http, TimeProvider clock) =>
        new(new GraphServiceClient(http, new AnonymousAuthenticationProvider()), GroupId, Random.Shared, clock, new RecordingLogger<GraphMeetingScheduler>());

    // The reporter is scoped in the API, so the refresh asks a scope for it as there.
    private static MeetingFreeTimesRefresh Refresh(
        GraphMeetingScheduler scheduler,
        TimeProvider clock,
        RecordingCronMonitor monitor,
        RecordingLogger<MeetingFreeTimesRefresh>? logger = null,
        RecordingIssueReporter? issues = null) =>
        new(
            scheduler,
            monitor,
            new ServiceCollection()
                .AddScoped<IIssueReporter>(_ => issues ?? new RecordingIssueReporter())
                .BuildServiceProvider()
                .GetRequiredService<IServiceScopeFactory>(),
            clock,
            logger ?? new RecordingLogger<MeetingFreeTimesRefresh>());

    /// <summary>Starts <paramref name="refresh"/>, winds <paramref name="clock"/> past every retry wait of every month, then stops it once its run checked in.</summary>
    private static async Task RunEveryAttemptAsync(MeetingFreeTimesRefresh refresh, ManualClock clock, RecordingCronMonitor monitor)
    {
        await refresh.StartAsync(Cancellation);

        foreach (var retryDelay in JobRetryPlan.Delays)
        {
            await UntilAsync(() => clock.Armed.Count(armed => armed == retryDelay) == Months.Count);
            clock.Advance(retryDelay);
        }

        await UntilAsync(() => monitor.Runs.Count == 1);
        await refresh.StopAsync(Cancellation);
    }

    /// <summary>Reads every month through <paramref name="scheduler"/> as a request would.</summary>
    private static async Task ReadEveryMonthAsync(GraphMeetingScheduler scheduler)
    {
        foreach (var month in Months)
        {
            await scheduler.GetFreeTimesAsync(month, Cancellation);
        }
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>A clock frozen at <see cref="Now"/> whose first read deadline to be disposed, once its read has ended, calls <see cref="Stop"/>.</summary>
    private sealed class StopAfterFirstReadClock : TimeProvider
    {
        private readonly Lock _gate = new();

        /// <summary>Stops the refresh.</summary>
        internal Func<Task>? Stop { get; set; }

        /// <summary>The stop, once a read has ended.</summary>
        internal Task? Stopping { get; private set; }

        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Deadline(this);

        // Under the lock, so a read ending at the same moment goes on only once the stop is requested.
        private void ReadEnded()
        {
            lock (_gate)
            {
                Stopping ??= Stop!();
            }
        }

        private sealed class Deadline(StopAfterFirstReadClock clock) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() => clock.ReadEnded();

            public ValueTask DisposeAsync()
            {
                Dispose();

                return ValueTask.CompletedTask;
            }
        }
    }

    // The run has no hook, so a test polls for what shows it got there before it winds the clock.
    private static async Task UntilAsync(Func<bool> condition)
    {
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        guard.CancelAfter(TimeSpan.FromSeconds(10));

        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), guard.Token);
        }
    }
}
