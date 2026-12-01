using FinoboPlatform.Core.Telemetry;

namespace FinoboPlatform.UnitTests.Support;

/// <summary>The schedule a daily job is expected to send, written out here rather than read from <c>CronSchedule.Daily</c>.</summary>
internal static class ExpectedDailySchedule
{
    /// <summary>A day's interval and two hours' margin, with <paramref name="maxRuntime"/>.</summary>
    internal static CronSchedule With(TimeSpan maxRuntime) => new(TimeSpan.FromDays(1), TimeSpan.FromHours(2), maxRuntime);
}
