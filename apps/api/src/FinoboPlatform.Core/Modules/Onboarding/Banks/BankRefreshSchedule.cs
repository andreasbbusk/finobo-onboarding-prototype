using FinoboPlatform.Core.Primitives;

namespace FinoboPlatform.Core.Modules.Onboarding.Banks;

/// <summary>When the bank list is due a refresh: every day at 05:00 Danish time.</summary>
public static class BankRefreshSchedule
{
    /// <summary>The Danish time of day the list is refreshed.</summary>
    public static readonly TimeOnly RefreshTime = new(5, 0);

    /// <summary>Whether rows stored at <paramref name="refreshedAt"/> predate the latest refresh time.</summary>
    /// <param name="refreshedAt"><see langword="null"/> for an empty table, which is always stale.</param>
    public static bool IsStale(DateTimeOffset? refreshedAt, DateTimeOffset now) =>
        refreshedAt is not { } stored || stored < LatestDueAt(now);

    /// <summary>The latest refresh time at or before <paramref name="now"/>.</summary>
    public static DateTimeOffset LatestDueAt(DateTimeOffset now)
    {
        var today = DanishDay(now);
        var dueToday = DueOn(today);

        return dueToday <= now ? dueToday : DueOn(today.AddDays(-1));
    }

    /// <summary>The first refresh time after <paramref name="now"/>.</summary>
    public static DateTimeOffset NextDueAt(DateTimeOffset now) => DueOn(DanishDay(LatestDueAt(now)).AddDays(1));

    private static DateOnly DanishDay(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, DanishTime.Zone).DateTime);

    // Copenhagen's clock changes between 02:00 and 03:00, so 05:00 always names exactly one instant.
    private static DateTimeOffset DueOn(DateOnly day)
    {
        var local = day.ToDateTime(RefreshTime);

        return new DateTimeOffset(local, DanishTime.Zone.GetUtcOffset(local));
    }
}
