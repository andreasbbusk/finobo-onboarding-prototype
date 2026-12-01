namespace FinoboPlatform.Core.Telemetry;

/// <summary>How often a job runs, and how late and how long a run may be before its cron monitor reports it, each rounded up to whole minutes as Sentry counts them.</summary>
/// <param name="Interval">Sent in days when it is whole days, and in minutes otherwise.</param>
public sealed record CronSchedule(TimeSpan Interval, TimeSpan Margin, TimeSpan MaxRuntime)
{
    /// <summary>A daily job's schedule: two hours' margin, so a missed run is 26 hours without a check-in.</summary>
    public static CronSchedule Daily(TimeSpan maxRuntime) => new(TimeSpan.FromDays(1), TimeSpan.FromHours(2), maxRuntime);
}
