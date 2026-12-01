namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A <see cref="TimeProvider"/> whose timers fire only when a test winds the clock to their due time.</summary>
// One-shot timers only: the period is ignored, which is all a CancellationTokenSource deadline
// asks of its provider.
internal sealed class ManualClock(DateTimeOffset now) : TimeProvider
{
    private readonly Lock _gate = new();

    private readonly List<ManualTimer> _armed = [];

    private DateTimeOffset _now = now;

    private int _fired;

    /// <summary>How many timers have fired so far.</summary>
    internal int Fired
    {
        get
        {
            lock (_gate)
            {
                return _fired;
            }
        }
    }

    /// <summary>How far ahead of the clock each armed timer is due.</summary>
    internal IReadOnlyList<TimeSpan> Armed
    {
        get
        {
            lock (_gate)
            {
                return [.. _armed.Select(timer => timer.DueAt - _now)];
            }
        }
    }

    /// <summary>The instant the clock has been wound to.</summary>
    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    /// <summary>A timer due <paramref name="dueTime"/> from now on this clock.</summary>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);

        var timer = new ManualTimer(this, () => callback(state));
        timer.Change(dueTime, period);

        return timer;
    }

    /// <summary>Winds the clock forward and fires, in the caller's thread, every timer now due.</summary>
    internal void Advance(TimeSpan by)
    {
        List<ManualTimer> due;

        lock (_gate)
        {
            _now += by;
            due = _armed.Where(timer => timer.DueAt <= _now).ToList();
            _armed.RemoveAll(due.Contains);
            _fired += due.Count;
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    private void Arm(ManualTimer timer, TimeSpan dueTime)
    {
        lock (_gate)
        {
            _armed.Remove(timer);

            if (dueTime != Timeout.InfiniteTimeSpan)
            {
                timer.DueAt = _now + dueTime;
                _armed.Add(timer);
            }
        }
    }

    private sealed class ManualTimer(ManualClock clock, Action fire) : ITimer
    {
        internal DateTimeOffset DueAt { get; set; }

        /// <inheritdoc/>
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            clock.Arm(this, dueTime);

            return true;
        }

        /// <inheritdoc/>
        public void Dispose() => clock.Arm(this, Timeout.InfiniteTimeSpan);

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            Dispose();

            return ValueTask.CompletedTask;
        }

        internal void Fire() => fire();
    }
}
