using System.Threading.RateLimiting;

namespace FinoboPlatform.HubSpotUpload.HubSpot;

/// <summary>Paces the upload's HubSpot calls below the account's limits, which Meetings shares.</summary>
internal sealed class HubSpotCallBudget : IDisposable
{
    /// <summary>HubSpot allows 5 search requests a second per account; one is left for Meetings.</summary>
    internal const int SearchesPerSecond = 4;

    /// <summary>HubSpot allows 190 calls per 10 seconds per account; the rest is left for Meetings.</summary>
    internal const int CallsPerSecond = 15;

    private readonly TokenBucketRateLimiter _searches = PerSecond(SearchesPerSecond);

    private readonly TokenBucketRateLimiter _calls = PerSecond(CallsPerSecond);

    /// <summary>Waits until a search, which also counts as a call, fits both budgets.</summary>
    internal async Task SearchAsync(CancellationToken cancellationToken)
    {
        await TakeAsync(_searches, cancellationToken);
        await TakeAsync(_calls, cancellationToken);
    }

    /// <summary>Waits until one more call fits the budget.</summary>
    internal Task CallAsync(CancellationToken cancellationToken) => TakeAsync(_calls, cancellationToken);

    /// <summary>Stops both budgets' refill timers.</summary>
    public void Dispose()
    {
        _searches.Dispose();
        _calls.Dispose();
    }

    private static async Task TakeAsync(TokenBucketRateLimiter budget, CancellationToken cancellationToken)
    {
        using var lease = await budget.AcquireAsync(1, cancellationToken);

        // The queue is unbounded, so a waiting call is refused only when the host disposes the budget.
        ObjectDisposedException.ThrowIf(!lease.IsAcquired, budget);
    }

    // Unbounded and oldest first, so every call gets through, in the order it asked.
    private static TokenBucketRateLimiter PerSecond(int permits) => new(new TokenBucketRateLimiterOptions
    {
        TokenLimit = permits,
        TokensPerPeriod = permits,
        ReplenishmentPeriod = TimeSpan.FromSeconds(1),
        QueueLimit = int.MaxValue,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        AutoReplenishment = true,
    });
}
