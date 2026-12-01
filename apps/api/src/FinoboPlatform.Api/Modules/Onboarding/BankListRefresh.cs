using FinoboPlatform.Core;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.Infrastructure.Jobs;
using Polly;

namespace FinoboPlatform.Api.Modules.Onboarding;

/// <summary>Copies the bank list from HubSpot into <c>platform.bank</c> daily at 05:00 Danish time, and for a request that finds it stale.</summary>
internal sealed partial class BankListRefresh(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ICronMonitor monitor,
    ILogger<BankListRefresh> logger) : BackgroundService, IBankListRefresh
{
    /// <summary>The cron monitor each daily run checks in to.</summary>
    internal const string MonitorSlug = "bank-list-refresh";

    /// <summary>The issue raised when a request's refresh or the daily run's last attempt fails: the list served stays as it was, or there is none.</summary>
    internal const string FailedIssue = "Bank list refresh failed";

    /// <summary>The daily run's schedule, sent with each check-in.</summary>
    // An attempt counts HubSpot's read and each database deadline once, so a database slow on every statement of the store
    // outlasts it and the run is reported timed out.
    internal static readonly CronSchedule Schedule = CronSchedule.Daily(JobRetry.MaxRuntime(Timeouts.HubSpotBankListRead + JobRetry.DatabaseCallDeadline));

    /// <summary>How long after a failed refresh a request serves what is stored without asking HubSpot or raising an issue.</summary>
    internal static readonly TimeSpan FailureCooldown = TimeSpan.FromMinutes(60);

    private readonly JobRetry<bool> _retry = new(clock, Failed);

    private readonly Lock _gate = new();

    private Task<bool>? _running;

    private DateTimeOffset? _failedAt;

    /// <inheritdoc/>
    public Task<bool> RefreshAsync() => StartOrJoin(skipInCooldown: true, raisesIssue: true);

    /// <summary>Refreshes at each 05:00 Danish time until the API stops.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Not at start: a request refreshes a stale list itself, and dev and previews scale to zero.
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = clock.GetUtcNow();
            await Task.Delay(BankRefreshSchedule.NextDueAt(now) - now, clock, stoppingToken);

            // Only this run checks in, since a request's refresh would hide a daily run that never came.
            await monitor.MonitorRunAsync(MonitorSlug, Schedule, () => RunDailyAsync(stoppingToken), stoppingToken);
        }
    }

    // Each attempt is a refresh a request may share, with the waits outside it, so a request never waits out a retry.
    // Tries even within the cooldown, so a HubSpot that has recovered is picked up at 05:00.
    private async Task<bool> RunDailyAsync(CancellationToken stoppingToken)
    {
        var attempt = 0;
        var outcome = await _retry.RunAsync(
            async cancellationToken => await StartOrJoin(skipInCooldown: false, raisesIssue: ++attempt == JobRetry.Attempts)
                .WaitAsync(cancellationToken),
            stoppingToken);

        // The refresh logs its own failures; nothing else logs a fault outside it.
        if (outcome.Exception is { } failure)
        {
            LogRefreshFailed(logger, failure.GetType().Name);
        }

        return !Failed(outcome);
    }

    // One refresh at a time on this replica; a caller arriving meanwhile shares its outcome.
    private Task<bool> StartOrJoin(bool skipInCooldown, bool raisesIssue)
    {
        lock (_gate)
        {
            if (_running is { IsCompleted: false })
            {
                return _running;
            }

            if (skipInCooldown && _failedAt is { } failedAt && clock.GetUtcNow() - failedAt < FailureCooldown)
            {
                return Task.FromResult(false);
            }

            _running = Task.Run(() => RunAsync(raisesIssue));

            return _running;
        }
    }

    private async Task<bool> RunAsync(bool raisesIssue)
    {
        var refreshed = await TryRefreshAsync(raisesIssue);

        lock (_gate)
        {
            _failedAt = refreshed ? null : clock.GetUtcNow();
        }

        return refreshed;
    }

    // Its own scope and no caller's token, since the refresh outlives the request that started it.
    private async Task<bool> TryRefreshAsync(bool raisesIssue)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        try
        {
            var banks = await scope.ServiceProvider.GetRequiredService<IBankSource>().ListAsync(CancellationToken.None);
            await scope.ServiceProvider
                .GetRequiredService<IBankRepository>()
                .ReplaceAsync(banks, clock.GetUtcNow(), CancellationToken.None);

            LogRefreshed(logger, banks.Count);

            return true;
        }
        catch (Exception failure)
        {
            // Deliberately wide, so every caller sharing the refresh gets an answer. The type only, never the
            // message; the repository has already logged a database failure's SQLSTATE.
            var reason = failure.GetType().Name;
            LogRefreshFailed(logger, reason);

            if (raisesIssue)
            {
                scope.ServiceProvider.GetRequiredService<IIssueReporter>().CaptureError(FailedIssue, IssueContext(failure, reason));
            }

            return false;
        }
    }

    private static bool Failed(Outcome<bool> outcome) => outcome.Exception is not null || !outcome.Result;

    // HubSpot's kind and status tell a missing scope from an outage, and neither names anything.
    private static Dictionary<string, object?> IssueContext(Exception failure, string reason)
    {
        var context = new Dictionary<string, object?>(StringComparer.Ordinal) { ["reason"] = reason };

        if (failure is HubSpotException hubSpot)
        {
            context["kind"] = hubSpot.Kind.ToString();
            context["status"] = hubSpot.Status;
        }

        return context;
    }

    [LoggerMessage(
        EventId = 85,
        Level = LogLevel.Information,
        Message = "Onboarding: refreshed {Count} banks from HubSpot")]
    private static partial void LogRefreshed(ILogger logger, int count);

    [LoggerMessage(
        EventId = 86,
        Level = LogLevel.Warning,
        Message = "Onboarding: the bank list refresh failed {Reason}")]
    private static partial void LogRefreshFailed(ILogger logger, string reason);
}
