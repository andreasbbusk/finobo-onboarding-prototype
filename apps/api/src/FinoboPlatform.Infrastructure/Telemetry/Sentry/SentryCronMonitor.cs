using System.Diagnostics;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.Hosting;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>The cron monitor over the Sentry hub, checking in from staging and production only. See <c>docs/api/shared/telemetry/sentry/alerts.md</c>.</summary>
internal sealed class SentryCronMonitor(IHub hub, IHostEnvironment environment) : ICronMonitor
{
    // Dev and its previews scale to zero, so their runs never come on schedule and the monitor would report them missed.
    private readonly bool _checksIn = environment.IsStaging() || environment.IsProduction();

    /// <summary>Checks in as started with the job's schedule, runs, then checks in as succeeded or failed with the run's duration.</summary>
    public async Task MonitorRunAsync(string slug, CronSchedule schedule, Func<Task<bool>> run, CancellationToken stoppingToken)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(run);

        if (!_checksIn)
        {
            await run();
            return;
        }

        // The hub catches whatever a check-in throws, so Sentry can never stop the job. The schedule goes with every
        // run, so the monitor is created and kept in step from here.
        var startTimestamp = Stopwatch.GetTimestamp();
        var checkInId = hub.CaptureCheckIn(slug, CheckInStatus.InProgress, configureMonitorOptions: options => Configure(options, schedule));

        try
        {
            Close(await run() ? CheckInStatus.Ok : CheckInStatus.Error);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // A deploy or restart stopping a run is no failure, and a check-in left open is reported timed out.
            Close(CheckInStatus.Ok);
            throw;
        }

        void Close(CheckInStatus status) => hub.CaptureCheckIn(slug, status, checkInId, Stopwatch.GetElapsedTime(startTimestamp));
    }

    // Whole days go as days, so a daily job keeps its one-day schedule.
    private static void Configure(SentryMonitorOptions options, CronSchedule schedule)
    {
        if (schedule.Interval.Ticks % TimeSpan.TicksPerDay == 0)
        {
            options.Interval((int)schedule.Interval.TotalDays, SentryMonitorInterval.Day);
        }
        else
        {
            options.Interval(WholeMinutes(schedule.Interval), SentryMonitorInterval.Minute);
        }

        options.CheckInMargin = TimeSpan.FromMinutes(WholeMinutes(schedule.Margin));
        options.MaxRuntime = TimeSpan.FromMinutes(WholeMinutes(schedule.MaxRuntime));
    }

    // Up, so a limit never lands under what it was set to.
    private static int WholeMinutes(TimeSpan span) => (int)Math.Ceiling(span.TotalMinutes);
}
