using System.Globalization;
using FinoboPlatform.Core;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Polly;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>Reads every month the booking calendar can show into the scheduler's cache at start and every interval, so a customer reads it from memory. See <c>docs/api/modules/meetings.md</c>.</summary>
internal sealed partial class MeetingFreeTimesRefresh(
    GraphMeetingScheduler scheduler,
    ICronMonitor monitor,
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<MeetingFreeTimesRefresh> logger) : BackgroundService
{
    /// <summary>The cron monitor each run checks in to.</summary>
    internal const string MonitorSlug = "meeting-free-times-refresh";

    /// <summary>The reason logged for a read that answered without every consultant's calendar, so it is tried again.</summary>
    internal const string NotEveryCalendarAnswered = nameof(NotEveryCalendarAnswered);

    /// <summary>Raised once per run in which a month's last kept read left a consultant's calendar unanswered for a fault of ours, naming every such consultant.</summary>
    internal const string UnansweredCalendarIssue = "The free times refresh kept a month without every consultant's calendar, so those consultants count as busy";

    /// <summary>The issue's context key holding each unanswered consultant's id and reason.</summary>
    internal const string ConsultantsKey = "consultants";

    /// <summary>The time from one run's start to the next's; with the run's max runtime, it makes the cache's lifetime.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    /// <summary>The run's schedule, sent with each check-in.</summary>
    // An attempt is every month's read at its deadline end to end, which covers a slot wait since other reads hold every
    // slot meanwhile.
    internal static readonly CronSchedule Schedule = new(
        Interval,
        Margin: TimeSpan.FromMinutes(5),
        MaxRuntime: JobRetry.MaxRuntime((MeetingHours.HorizonMonths + 1) * Timeouts.GraphMeetingRead));

    private readonly JobRetry<IReadOnlyList<UnansweredCalendar>> _retry = new(
        clock,
        Failed,
        arguments => LogAttemptFailed(
            logger,
            arguments.Context.Properties.GetValue(JobRetry.Subject, string.Empty),
            arguments.AttemptNumber + 1,
            Reason(arguments.Outcome)));

    // One short of the mailbox queue's slots, so the refresh alone never fills it.
    private readonly SemaphoreSlim _readSlots = new(MailboxQueueHandler.Limit - 1);

    /// <summary>Refreshes at start, then once per interval until the API stops.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);

        do
        {
            await monitor.MonitorRunAsync(
                MonitorSlug,
                Schedule,
                () => RefreshAsync(MeetingSlotsService.MonthsWithSlotsLeft(clock.GetUtcNow()), stoppingToken),
                stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Reads each of <paramref name="months"/> past its kept entry, each retrying on its own, so one month's waits hold up no other.</summary>
    /// <returns>Whether every month had an attempt kept.</returns>
    internal async Task<bool> RefreshAsync(IReadOnlyList<DateOnly> months, CancellationToken stoppingToken)
    {
        var outcomes = await Task.WhenAll(months.Select(month => RefreshMonthAsync(month, stoppingToken)));

        // Each consultant once, however many months left them unanswered; a fault in Graph's own code is Microsoft's, so it stays a warning.
        List<UnansweredCalendar> unanswered =
        [
            .. outcomes.SelectMany(outcome => outcome.Result ?? [])
                .Where(calendar => GraphMeetingScheduler.IsOurFault(calendar.Reason))
                .DistinctBy(calendar => calendar.ConsultantId),
        ];

        if (unanswered.Count > 0)
        {
            ReportUnanswered(unanswered);
        }

        return outcomes.All(outcome => outcome.Exception is null);
    }

    // The last attempt's outcome, or the last kept read where that attempt threw; an answer without every calendar is
    // kept, so only a month whose every attempt threw fails.
    private async Task<Outcome<IReadOnlyList<UnansweredCalendar>>> RefreshMonthAsync(DateOnly month, CancellationToken stoppingToken)
    {
        var monthName = MonthName(month);
        IReadOnlyList<UnansweredCalendar>? keptUnanswered = null;
        var outcome = await _retry.RunAsync(async cancellationToken => keptUnanswered = await ReadAsync(month, cancellationToken), stoppingToken, monthName);

        if (outcome.Exception is not null && keptUnanswered is not null)
        {
            LogLastAttemptFailedAfterKeptRead(logger, monthName, JobRetry.Attempts, Reason(outcome));

            return Outcome.FromResult(keptUnanswered);
        }

        if (outcome.Exception is not null)
        {
            LogLastAttemptFailed(logger, monthName, JobRetry.Attempts, Reason(outcome));
        }

        return outcome;
    }

    // Taken per attempt, so a retry's wait holds no slot.
    private async ValueTask<IReadOnlyList<UnansweredCalendar>> ReadAsync(DateOnly month, CancellationToken cancellationToken)
    {
        await _readSlots.WaitAsync(cancellationToken);

        try
        {
            return (await scheduler.ReadFreeTimesAsync(month, cancellationToken)).Unanswered;
        }
        finally
        {
            _readSlots.Release();
        }
    }

    // One event per run, so the issue stays under the release-errors alert's hourly count however many consultants it names.
    private void ReportUnanswered(List<UnansweredCalendar> unanswered)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<IIssueReporter>().CaptureError(
            UnansweredCalendarIssue,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [ConsultantsKey] = unanswered.Select(calendar => new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["consultantId"] = calendar.ConsultantId,
                    ["reason"] = calendar.Reason,
                }).ToList(),
            });
    }

    // Any failure, and an answer without every consultant's calendar, so a calendar that recovers is picked up.
    private static bool Failed(Outcome<IReadOnlyList<UnansweredCalendar>> outcome) => outcome.Exception is not null || outcome.Result is { Count: > 0 };

    // The cause holds Graph's statuses, code and message; anything else is named by its type alone.
    private static string Reason(Outcome<IReadOnlyList<UnansweredCalendar>> outcome) => outcome.Exception switch
    {
        null => NotEveryCalendarAnswered,
        { InnerException: GraphFailureException cause } => cause.Message,
        var failure => (failure.InnerException ?? failure).GetType().Name,
    };

    private static string MonthName(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    // The month, the attempt and the reason; the reason can name a consultant through Graph's message, which alone says what failed.
    [LoggerMessage(
        EventId = 113,
        Level = LogLevel.Warning,
        Message = "Meetings: refreshing the free times of {Month} failed on attempt {Attempt} ({Reason}), so it is retried")]
    private static partial void LogAttemptFailed(ILogger logger, string month, int attempt, string reason);

    [LoggerMessage(
        EventId = 114,
        Level = LogLevel.Error,
        Message = "Meetings: refreshing the free times of {Month} failed on its last attempt {Attempt} ({Reason}), so customers read it from Graph once any kept read of it expires")]
    private static partial void LogLastAttemptFailed(ILogger logger, string month, int attempt, string reason);

    [LoggerMessage(
        EventId = 121,
        Level = LogLevel.Warning,
        Message = "Meetings: refreshing the free times of {Month} failed on its last attempt {Attempt} ({Reason}), so customers read what an earlier attempt in this run kept")]
    private static partial void LogLastAttemptFailedAfterKeptRead(ILogger logger, string month, int attempt, string reason);
}
