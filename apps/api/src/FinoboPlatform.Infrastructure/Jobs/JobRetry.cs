using Npgsql;
using Polly;
using Polly.Retry;

namespace FinoboPlatform.Infrastructure.Jobs;

/// <summary>The retry plan the scheduled jobs share: a failed attempt is tried again after 30 s, 1 min and 2 min, Polly doubling each wait.</summary>
// DatabaseCallDeadline and DeadLetterPurge.ServiceBusCallDeadline stay out of Core's Timeouts: they restate Npgsql's and
// the Service Bus SDK's defaults to bound MaxRuntime, and set no timeout of ours.
public static class JobRetry
{
    private const int Retries = 3;
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(30);

    /// <summary>What a run works on, such as a month or a queue, on each attempt's context for the per-attempt log.</summary>
    internal static readonly ResiliencePropertyKey<string> Subject = new("job-retry-subject");

    /// <summary>How many times a run tries, the first attempt included.</summary>
    public static int Attempts => Retries + 1;

    /// <summary>A database call at Npgsql's default deadlines, once each: the wait for a connection and one command's timeout.</summary>
    // Not an upper bound: an attempt runs several statements, so a database slow on every one outlasts it and its run is reported timed out.
    public static TimeSpan DatabaseCallDeadline { get; } =
        TimeSpan.FromSeconds(new NpgsqlConnectionStringBuilder().Timeout + new NpgsqlConnectionStringBuilder().CommandTimeout);

    /// <summary>A run's longest time: every attempt at <paramref name="attemptDeadline"/>, every wait, and a minute, as Sentry may count the run from the minute it began.</summary>
    // Doubling waits sum to the first one times 2^retries - 1.
    public static TimeSpan MaxRuntime(TimeSpan attemptDeadline) =>
        (Attempts * attemptDeadline) + (FirstDelay * (Math.Pow(2, Retries) - 1)) + TimeSpan.FromMinutes(1);

    /// <summary>A pipeline on <paramref name="clock"/> retrying each outcome <paramref name="failed"/> holds for, calling <paramref name="onRetry"/> before each wait.</summary>
    // Built without Polly's telemetry, which logs the exception, and the text of one can name a person.
    internal static ResiliencePipeline<T> Pipeline<T>(TimeProvider clock, Func<Outcome<T>, bool> failed, Action<OnRetryArguments<T>>? onRetry = null) =>
        new ResiliencePipelineBuilder<T> { TimeProvider = clock }
            .AddRetry(new RetryStrategyOptions<T>
            {
                MaxRetryAttempts = Retries,
                Delay = FirstDelay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = false,

                // Polly retries nothing once the host's stop has cancelled its token.
                ShouldHandle = arguments => ValueTask.FromResult(failed(arguments.Outcome)),
                OnRetry = arguments =>
                {
                    onRetry?.Invoke(arguments);

                    return ValueTask.CompletedTask;
                },
            })
            .Build();
}
