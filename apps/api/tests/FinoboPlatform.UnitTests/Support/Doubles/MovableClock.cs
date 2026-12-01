namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// A <see cref="TimeProvider"/> a test can wind forward, so one store can be
/// observed at two moments and a window seen closing.
/// </summary>
internal sealed class MovableClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    /// <summary>The instant the clock has been wound to.</summary>
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>Winds the clock forward.</summary>
    internal void Advance(TimeSpan by) => _now += by;
}
