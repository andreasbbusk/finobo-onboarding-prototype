namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>The Copenhagen dates a consultant with a complete row can be booked between.</summary>
/// <param name="ActiveFrom">The first day they can be booked.</param>
/// <param name="InactiveFrom">The first day they cannot; null is no end.</param>
public sealed record MeetingConsultantDates(Guid ConsultantId, DateOnly ActiveFrom, DateOnly? InactiveFrom)
{
    /// <summary>Whether <paramref name="dates"/> let <paramref name="consultantId"/> be booked at <paramref name="startsAt"/>; never without dates of their own.</summary>
    public static bool AllowBookingAt(IReadOnlyList<MeetingConsultantDates> dates, Guid consultantId, DateTimeOffset startsAt)
    {
        ArgumentNullException.ThrowIfNull(dates);

        var day = MeetingCalendar.DayOf(startsAt);

        return dates.Any(consultant =>
            consultant.ConsultantId == consultantId && consultant.ActiveFrom <= day && (consultant.InactiveFrom is null || day < consultant.InactiveFrom));
    }
}
