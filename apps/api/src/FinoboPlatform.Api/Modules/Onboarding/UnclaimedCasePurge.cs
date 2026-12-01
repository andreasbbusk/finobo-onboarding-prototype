using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Jobs;

namespace FinoboPlatform.Api.Modules.Onboarding;

/// <summary>Deletes unclaimed onboarding cases 30 days after their claim expired, since nothing else ever does (D192).</summary>
internal sealed partial class UnclaimedCasePurge(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ICronMonitor monitor,
    ILogger<UnclaimedCasePurge> logger) : BackgroundService
{
    /// <summary>The cron monitor each run checks in to.</summary>
    internal const string MonitorSlug = "unclaimed-case-purge";

    /// <summary>The issue raised for a run whose every attempt failed: a case kept past retention has no legal basis.</summary>
    internal const string FailedIssue = "Unclaimed case purge failed";

    /// <summary>How long a case is kept after its claim expired.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    /// <summary>The run's schedule, sent with each check-in.</summary>
    // Counted from the replica's start, which a deploy restarts. An attempt counts each database deadline once, so a database
    // slow on every delete outlasts it and the run is reported timed out.
    internal static readonly CronSchedule Schedule = CronSchedule.Daily(JobRetry.MaxRuntime(JobRetry.DatabaseCallDeadline));

    private readonly JobRetry<int> _retry = new(
        clock,
        outcome => outcome.Exception is not null,

        // Only an exception is retried, so a retried outcome holds one.
        arguments => LogPurgeFailed(logger, arguments.AttemptNumber + 1, arguments.Outcome.Exception!.GetType().Name));

    /// <summary>Purges once, retrying a failed attempt, and reports the failure once every attempt failed; throws only on a stop.</summary>
    /// <returns>Whether the purge succeeded.</returns>
    internal async Task<bool> PurgeAsync(CancellationToken stoppingToken)
    {
        var outcome = await _retry.RunAsync(DeleteExpiredAsync, stoppingToken);

        if (outcome.Exception is { } failure)
        {
            // The type only, never the message; the repository has already logged a database failure's SQLSTATE.
            ReportFailure(failure.GetType().Name);

            return false;
        }

        LogPurged(logger, outcome.Result);

        return true;
    }

    /// <summary>Purges at start, then once per interval until the API stops.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Schedule.Interval, clock);

        // At start too, since a replica may not live a whole interval.
        do
        {
            await monitor.MonitorRunAsync(MonitorSlug, Schedule, () => PurgeAsync(stoppingToken), stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    // A scope per attempt: the repository and its context are scoped, and this service is a singleton.
    private async ValueTask<int> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<IOnboardingRepository>()
            .DeleteUnclaimedCasesAsync(clock.GetUtcNow() - Retention, cancellationToken);
    }

    // A scope of its own, since the issue reporter is scoped and the run's scope is gone.
    private void ReportFailure(string reason)
    {
        LogPurgeFailed(logger, JobRetry.Attempts, reason);

        using var scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<IIssueReporter>().CaptureError(
            FailedIssue,
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["reason"] = reason });
    }

    // A count, an attempt and a failure reason only: a case's person id is the bearer key to it.
    [LoggerMessage(
        EventId = 81,
        Level = LogLevel.Information,
        Message = "Onboarding: purged {Count} unclaimed cases")]
    private static partial void LogPurged(ILogger logger, int count);

    [LoggerMessage(
        EventId = 82,
        Level = LogLevel.Warning,
        Message = "Onboarding: the unclaimed case purge failed on attempt {Attempt} {Reason}")]
    private static partial void LogPurgeFailed(ILogger logger, int attempt, string reason);
}
