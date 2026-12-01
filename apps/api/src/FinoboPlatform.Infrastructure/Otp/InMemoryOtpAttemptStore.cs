using FinoboPlatform.Core.Modules.Otp.Interfaces;

namespace FinoboPlatform.Infrastructure.Otp;

/// <summary>
/// The live OTP quotas, held in this process's memory and so counted per replica.
/// See <c>docs/api/shared/rate-limiting.md</c>.
/// </summary>
internal sealed class InMemoryOtpAttemptStore(TimeProvider clock) : IOtpAttemptStore
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    // One lock over every read-modify-write: two concurrent verifies over a plain dictionary would
    // charge one attempt, and a ConcurrentDictionary cannot make the increment and the sweep one step.
    private readonly Lock _gate = new();

    private readonly Dictionary<(string Phone, TimeSpan Length), Window> _sends = [];

    private readonly Dictionary<(string Phone, TimeSpan Length), Window> _verifyAttempts = [];

    private DateTimeOffset _nextSweep;

    /// <summary>Charges one send against the number.</summary>
    /// <returns>The number of sends now standing in the window, and when that window ends.</returns>
    public (int Count, DateTimeOffset WindowEnd) CountSend(string phone, TimeSpan window)
    {
        var charged = Increment(_sends, (phone, window));

        return (charged.Count, charged.ExpiresAt);
    }

    /// <summary>Sends standing against the number in the window, without charging one.</summary>
    public int Sends(string phone, TimeSpan window) => StandingCount(_sends, (phone, window));

    /// <summary>Gives back one send in the window ending at <paramref name="windowEnd"/>, which stays open where it is.</summary>
    public void RefundSend(string phone, TimeSpan window, DateTimeOffset windowEnd)
    {
        var key = (phone, window);

        lock (_gate)
        {
            // Only the window the send was counted in: one opened since never held this charge.
            if (_sends.TryGetValue(key, out var entry) && entry.ExpiresAt == windowEnd)
            {
                _sends[key] = entry with { Count = entry.Count - 1 };
            }
        }
    }

    /// <summary>Charges one verify attempt against the number.</summary>
    /// <returns>The number of attempts now standing in the window.</returns>
    public int CountVerifyAttempt(string phone, TimeSpan window) => Increment(_verifyAttempts, (phone, window)).Count;

    /// <summary>Attempts standing against the number in the window, without charging one.</summary>
    public int VerifyAttempts(string phone, TimeSpan window) => StandingCount(_verifyAttempts, (phone, window));

    /// <summary>Forgets the number's attempts in the window, as a successful verify does.</summary>
    public void ClearVerifyAttempts(string phone, TimeSpan window)
    {
        lock (_gate)
        {
            _verifyAttempts.Remove((phone, window));
        }
    }

    private int StandingCount(
        Dictionary<(string Phone, TimeSpan Length), Window> counters, (string Phone, TimeSpan Length) key)
    {
        lock (_gate)
        {
            return counters.TryGetValue(key, out var entry) && entry.IsLive(clock.GetUtcNow()) ? entry.Count : 0;
        }
    }

    private Window Increment(
        Dictionary<(string Phone, TimeSpan Length), Window> counters, (string Phone, TimeSpan Length) key)
    {
        var now = clock.GetUtcNow();

        lock (_gate)
        {
            SweepWhenDue(now);

            var next = counters.TryGetValue(key, out var entry) && entry.IsLive(now)
                ? entry with { Count = entry.Count + 1 }
                : new Window(1, now + key.Length);

            counters[key] = next;

            return next;
        }
    }

    // There is no background eviction, so without a sweep one-off numbers grow the dictionaries without
    // bound; at most once a minute, because a full scan on every increment costs quadratically.
    private void SweepWhenDue(DateTimeOffset now)
    {
        if (now < _nextSweep)
        {
            return;
        }

        Sweep(_sends, now);
        Sweep(_verifyAttempts, now);
        _nextSweep = now + SweepInterval;
    }

    private static void Sweep(Dictionary<(string Phone, TimeSpan Length), Window> counters, DateTimeOffset now)
    {
        foreach (var (key, entry) in counters)
        {
            if (!entry.IsLive(now))
            {
                counters.Remove(key);
            }
        }
    }

    private readonly record struct Window(int Count, DateTimeOffset ExpiresAt)
    {
        /// <summary>Strictly after, so the boundary tick belongs to the next window.</summary>
        internal bool IsLive(DateTimeOffset now) => ExpiresAt > now;
    }
}
