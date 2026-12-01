using System.Threading.RateLimiting;

namespace FinoboPlatform.EntraMailRouter.OtpSend;

/// <summary>At most five codes to one address in any fifteen minutes, delivered or still in flight, counted in this process.</summary>
// In memory because the router runs as exactly one replica.
internal sealed class RecipientSendCap : IDisposable
{
    private const int PermitLimit = 5;

    // One segment a minute, so a delivered code counts against the cap for between 14 and 15 minutes.
    private const int SegmentsPerWindow = 15;

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    // Keyed by bucket; the limiter drops a partition about ten seconds after its window empties.
    private readonly PartitionedRateLimiter<string> _delivered =
        PartitionedRateLimiter.Create<string, string>(bucket =>
            RateLimitPartition.GetSlidingWindowLimiter(
                bucket,
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = PermitLimit,
                    Window = Window,
                    SegmentsPerWindow = SegmentsPerWindow,
                    QueueLimit = 0,
                }));

    // Only a bucket with a send in flight has an entry, so idle addresses cost nothing.
    private readonly Dictionary<string, int> _inFlight = new(StringComparer.Ordinal);

    // One lock over both counts, so concurrent callouts cannot each see the last free place.
    private readonly Lock _gate = new();

    /// <summary>Holds one of the address's places for a send.</summary>
    /// <returns><see langword="null"/> when delivered and in-flight sends already fill the cap.</returns>
    internal SendReservation? TryReserve(string emailAddress)
    {
        var bucket = BucketOf(emailAddress);

        lock (_gate)
        {
            var inFlight = _inFlight.GetValueOrDefault(bucket);
            if (AvailablePermits(bucket) <= inFlight)
            {
                return null;
            }

            _inFlight[bucket] = inFlight + 1;
        }

        return new SendReservation(this, bucket);
    }

    /// <summary>Turns an in-flight place into a delivered code, which holds it until the window slides past.</summary>
    // The permit stays spent after Dispose: a window limiter returns permits only as the window slides.
    internal void CountDelivered(string bucket)
    {
        lock (_gate)
        {
            _delivered.AttemptAcquire(bucket).Dispose();
            EndInFlight(bucket);
        }
    }

    /// <summary>Gives an in-flight place back.</summary>
    internal void Release(string bucket)
    {
        lock (_gate)
        {
            EndInFlight(bucket);
        }
    }

    /// <summary>Stops the limiter's replenishment timer.</summary>
    public void Dispose() => _delivered.Dispose();

    // Hashed so the process holds no address; normalised so case and padding cannot open a second bucket.
    private static string BucketOf(string emailAddress) => Sha256Hex.Of(emailAddress.Trim().ToLowerInvariant());

    // A window limiter always reports statistics; reading none as a full cap fails closed.
    private long AvailablePermits(string bucket) => _delivered.GetStatistics(bucket)?.CurrentAvailablePermits ?? 0;

    private void EndInFlight(string bucket)
    {
        var inFlight = _inFlight[bucket] - 1;
        if (inFlight == 0)
        {
            _inFlight.Remove(bucket);
        }
        else
        {
            _inFlight[bucket] = inFlight;
        }
    }
}
