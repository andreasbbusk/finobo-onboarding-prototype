namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>When a meeting can start: on the half-hour grid, in opening hours, past the notice and before the horizon.</summary>
public static class MeetingHours
{
    /// <summary>How many months past now the horizon lies, so a month further out than this offers no time.</summary>
    public const int HorizonMonths = 2;

    /// <summary>The grid's step, and every meeting's length.</summary>
    public static readonly TimeSpan Length = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan Notice = TimeSpan.FromMinutes(30);

    private static readonly TimeOnly Opens = new(8, 0);

    private static readonly TimeOnly Closes = new(20, 0);

    /// <summary>The slots in the month <paramref name="monthOffset"/> months past <paramref name="now"/>'s, earliest first.</summary>
    /// <returns>Empty for a month wholly past the horizon or the notice.</returns>
    public static IReadOnlyList<MeetingSlot> SlotsIn(DateTimeOffset now, int monthOffset) =>
        [.. AllSlotsInMonth(MeetingCalendar.MonthStart(now, monthOffset)).Where(slot => IsBetweenNoticeAndHorizon(now, slot.StartsAt))];

    /// <summary>Every slot in the opening hours of the month starting <paramref name="month"/>, earliest first, the notice and the horizon aside.</summary>
    public static IReadOnlyList<MeetingSlot> AllSlotsInMonth(DateOnly month) =>
        [.. MeetingCalendar.Days(month, month.AddMonths(1)).SelectMany(StartsOn).Select(SlotAt)];

    /// <summary>Every slot in <paramref name="day"/>'s opening hours, earliest first, the notice and the horizon aside.</summary>
    public static IReadOnlyList<MeetingSlot> SlotsOn(DateOnly day) => [.. StartsOn(day).Select(SlotAt)];

    /// <summary>Whether <paramref name="start"/> is past the notice and before the horizon at <paramref name="now"/>.</summary>
    public static bool IsBetweenNoticeAndHorizon(DateTimeOffset now, DateTimeOffset start) =>
        start >= now + Notice
        // On the Copenhagen clock, so a summer-time change between now and then does not move it an hour.
        && start < MeetingCalendar.AtLocal(MeetingCalendar.InZone(now).DateTime.AddMonths(HorizonMonths));

    /// <summary>The meeting that starts at <paramref name="start"/>.</summary>
    public static MeetingSlot SlotAt(DateTimeOffset start) => new(start, start + Length);

    private static IEnumerable<DateTimeOffset> StartsOn(DateOnly day)
    {
        for (var start = Opens; start.Add(Length) <= Closes; start = start.Add(Length))
        {
            yield return MeetingCalendar.AtLocal(day.ToDateTime(start));
        }
    }
}
