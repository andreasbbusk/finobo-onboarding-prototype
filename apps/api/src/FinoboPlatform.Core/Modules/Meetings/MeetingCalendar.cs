using FinoboPlatform.Core.Primitives;

namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>The calendar the meeting link's times are read and shown in.</summary>
public static class MeetingCalendar
{
    /// <summary>The IANA zone a slot's day and month are computed in.</summary>
    public const string TimeZoneId = DanishTime.ZoneId;

    /// <summary>How many months past the current one the slots can be read.</summary>
    public const int MaxMonthOffset = 12;

    private static readonly TimeZoneInfo Zone = DanishTime.Zone;

    /// <summary>The same instant, with the zone's offset at that instant.</summary>
    public static DateTimeOffset InZone(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Zone);

    /// <summary>The zone's date at <paramref name="instant"/>.</summary>
    public static DateOnly DayOf(DateTimeOffset instant) => DateOnly.FromDateTime(InZone(instant).DateTime);

    /// <summary>A wall-clock time in the zone, with the offset that applies to it.</summary>
    public static DateTimeOffset AtLocal(DateTime local) => new(local, Zone.GetUtcOffset(local));

    /// <summary>The first day of the month <paramref name="monthOffset"/> months past <paramref name="instant"/>'s, in the zone.</summary>
    public static DateOnly MonthStart(DateTimeOffset instant, int monthOffset = 0)
    {
        var local = InZone(instant);

        return new DateOnly(local.Year, local.Month, 1).AddMonths(monthOffset);
    }

    /// <summary>Each day from <paramref name="first"/> up to, not including, <paramref name="end"/>.</summary>
    public static IEnumerable<DateOnly> Days(DateOnly first, DateOnly end)
    {
        for (var day = first; day < end; day = day.AddDays(1))
        {
            yield return day;
        }
    }
}
