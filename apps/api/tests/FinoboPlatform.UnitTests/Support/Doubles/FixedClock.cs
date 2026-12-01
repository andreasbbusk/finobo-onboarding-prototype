namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>A <see cref="TimeProvider"/> stopped at one instant.</summary>
internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    /// <summary>The instant the clock was constructed with, on every call.</summary>
    public override DateTimeOffset GetUtcNow() => now;
}
