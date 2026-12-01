using System.Runtime.CompilerServices;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Jobs;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.ServiceBus;

/// <summary>Deletes each purged queue's dead letters once they are 30 days old; the dead-letter queue never expires them itself.</summary>
public sealed partial class DeadLetterPurge(
    IEnumerable<PurgeTarget> purgeTargets,
    ICronMonitor monitor,
    TimeProvider clock,
    ILogger<DeadLetterPurge> logger) : BackgroundService
{
    /// <summary>The cron monitor each run checks in to.</summary>
    internal const string MonitorSlug = "dead-letter-purge";

    /// <summary>How long a dead letter is kept for a person to read.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    /// <summary>The run's schedule, sent with each check-in.</summary>
    // Counted from the replica's start, which a deploy restarts. An attempt counts one Service Bus call, so many letters, or a
    // namespace slow on every receive and complete, outlast it and the run is reported timed out.
    internal static readonly CronSchedule Schedule = CronSchedule.Daily(JobRetry.MaxRuntime(ServiceBusCallDeadline()));

    private readonly JobRetry<int> _retry = new(
        clock,
        outcome => outcome.Exception is not null,

        // Only an exception is retried, so a retried outcome holds one.
        arguments => LogPurgeFailed(
            logger,
            arguments.Context.Properties.GetValue(JobRetry.Subject, string.Empty),
            arguments.AttemptNumber + 1,
            FailureReason.Of(arguments.Outcome.Exception!)));

    /// <summary>Purges each queue, each retrying on its own, so one queue's waits hold up no other.</summary>
    /// <returns>Whether every queue was purged.</returns>
    internal async Task<bool> PurgeAsync(CancellationToken stoppingToken)
    {
        var queuesPurged = await Task.WhenAll(purgeTargets.Select(target => PurgeQueueAsync(target, stoppingToken)));

        return queuesPurged.All(queuePurged => queuePurged);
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

    // Every try at the SDK's default retry: each at its timeout, and each wait at its longest.
    private static TimeSpan ServiceBusCallDeadline()
    {
        var retry = new ServiceBusRetryOptions();

        return ((retry.MaxRetries + 1) * retry.TryTimeout) + (retry.MaxRetries * retry.MaxDelay);
    }

    // Whether the queue was purged.
    private async Task<bool> PurgeQueueAsync(PurgeTarget target, CancellationToken stoppingToken)
    {
        // Kept across attempts: a letter an attempt completed stays deleted when that attempt then fails.
        var completed = new StrongBox<int>();
        var outcome = await _retry.RunAsync(
            cancellationToken => CompleteExpiredAsync(target, completed, cancellationToken),
            stoppingToken,
            target.QueueName);

        if (outcome.Exception is { } failure)
        {
            LogPurgeFailed(logger, target.QueueName, JobRetry.Attempts, FailureReason.Of(failure));

            return false;
        }

        LogPurged(logger, outcome.Result, target.QueueName);

        return true;
    }

    // The dead-letter queue hands letters out in the order they arrived, so the first one inside retention ends the run.
    // Returns completed's total, every earlier attempt's letters included.
    private async ValueTask<int> CompleteExpiredAsync(PurgeTarget target, StrongBox<int> completed, CancellationToken stoppingToken)
    {
        await using var receiver = target.Client.CreateReceiver(
            target.QueueName,
            new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });

        // The SDK exposes no dead-letter time, and EnqueuedTime is never later than it, so this errs towards deleting.
        var cutoff = clock.GetUtcNow() - Retention;
        var letter = await receiver.ReceiveMessageAsync(cancellationToken: stoppingToken);

        while (letter is not null && letter.EnqueuedTime < cutoff)
        {
            await receiver.CompleteMessageAsync(letter, stoppingToken);
            completed.Value++;
            letter = await receiver.ReceiveMessageAsync(cancellationToken: stoppingToken);
        }

        if (letter is not null)
        {
            await receiver.AbandonMessageAsync(letter, cancellationToken: stoppingToken);
        }

        return completed.Value;
    }

    // A count, the queue's name, an attempt and a failure reason only: every dead letter carries a person's email.
    [LoggerMessage(
        EventId = 78,
        Level = LogLevel.Information,
        Message = "Purged {Count} expired dead letters from {QueueName}")]
    private static partial void LogPurged(ILogger logger, int count, string queueName);

    [LoggerMessage(
        EventId = 79,
        Level = LogLevel.Warning,
        Message = "The dead-letter purge of {QueueName} failed on attempt {Attempt} {Reason}")]
    private static partial void LogPurgeFailed(ILogger logger, string queueName, int attempt, string reason);
}
