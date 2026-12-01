namespace FinoboPlatform.UnitTests.Support;

/// <summary>The retry plan the scheduled jobs are expected to follow, written out here rather than read from <c>JobRetry</c>.</summary>
internal static class JobRetryPlan
{
    /// <summary>The wait before each retry, in order.</summary>
    internal static readonly IReadOnlyList<TimeSpan> Delays = [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2)];

    /// <summary>Every wait of one run, added up.</summary>
    internal static TimeSpan TotalWait => Delays.Aggregate(TimeSpan.Zero, (total, delay) => total + delay);
}
