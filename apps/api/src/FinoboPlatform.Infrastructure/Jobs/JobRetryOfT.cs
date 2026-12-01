using Polly;
using Polly.Retry;

namespace FinoboPlatform.Infrastructure.Jobs;

/// <summary>A job's run under the shared retry plan, on <paramref name="clock"/>, retrying each outcome <paramref name="failed"/> holds for and calling <paramref name="onRetry"/> before each wait.</summary>
public sealed class JobRetry<T>(TimeProvider clock, Func<Outcome<T>, bool> failed, Action<OnRetryArguments<T>>? onRetry = null)
{
    private readonly ResiliencePipeline<T> _pipeline = JobRetry.Pipeline(clock, failed, onRetry);

    private readonly Func<Outcome<T>, bool> _failed = failed;

    /// <summary>Runs <paramref name="attempt"/> through the retry plan, with <paramref name="subject"/> on each attempt's context.</summary>
    /// <returns>The last attempt's outcome, an exception it threw included.</returns>
    /// <exception cref="OperationCanceledException">The host has stopped and the outcome failed, so the run ends as stopped.</exception>
    public async Task<Outcome<T>> RunAsync(Func<CancellationToken, ValueTask<T>> attempt, CancellationToken stoppingToken, string? subject = null)
    {
        var resilienceContext = ResilienceContextPool.Shared.Get(stoppingToken);

        if (subject is not null)
        {
            resilienceContext.Properties.Set(JobRetry.Subject, subject);
        }

        Outcome<T> outcome;

        try
        {
            outcome = Outcome.FromResult(await _pipeline.ExecuteAsync(context => attempt(context.CancellationToken), resilienceContext));
        }
        catch (Exception failure)
        {
            // Deliberately wide, since an escaping exception stops the API.
            outcome = Outcome.FromException<T>(failure);
        }
        finally
        {
            ResilienceContextPool.Shared.Return(resilienceContext);
        }

        if (_failed(outcome))
        {
            stoppingToken.ThrowIfCancellationRequested();
        }

        return outcome;
    }
}
