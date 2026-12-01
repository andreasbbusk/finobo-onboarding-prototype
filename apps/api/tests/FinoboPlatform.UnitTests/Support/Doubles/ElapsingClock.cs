namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A <see cref="TimeProvider"/> whose timers advance the clock by their delay and fire at once, so a retry window takes no wall-clock time.</summary>
internal sealed class ElapsingClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    /// <summary>The instant the elapsed delays have carried the clock to.</summary>
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>Moves the clock on by <paramref name="dueTime"/>, then fires immediately.</summary>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);

        _now += dueTime;

        // Queued rather than invoked here: the caller has not yet been handed the timer it
        // is expected to hold while the callback runs.
        var timer = new ImmediateTimer();
        ThreadPool.QueueUserWorkItem(_ => callback(state));

        return timer;
    }

    private sealed class ImmediateTimer : ITimer
    {
        /// <inheritdoc/>
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        /// <inheritdoc/>
        public void Dispose()
        {
        }

        /// <inheritdoc/>
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
