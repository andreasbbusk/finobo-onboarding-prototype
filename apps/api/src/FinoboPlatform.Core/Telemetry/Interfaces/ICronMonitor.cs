namespace FinoboPlatform.Core.Telemetry.Interfaces;

/// <summary>Reports each run of a scheduled job to its cron monitor, so a run that failed or never came raises an issue. See <c>docs/api/shared/telemetry/sentry/alerts.md</c>.</summary>
public interface ICronMonitor
{
    /// <summary>Runs <paramref name="run"/> between a check-in saying it started and one saying whether it succeeded.</summary>
    /// <param name="slug">The monitor's name. A constant, never caller-supplied text.</param>
    /// <param name="schedule">The job's own schedule, which the monitor is kept in step with.</param>
    /// <param name="run">The job's run, returning whether it succeeded.</param>
    /// <param name="stoppingToken">The host's stop: a run it cancels checks in as succeeded, and the cancellation goes on.</param>
    Task MonitorRunAsync(string slug, CronSchedule schedule, Func<Task<bool>> run, CancellationToken stoppingToken);
}
