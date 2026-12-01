namespace FinoboPlatform.Core.Modules.Meetings.Interfaces;

/// <summary><c>platform.meeting_closed_day</c>: the Copenhagen dates the meeting link offers no time on.</summary>
public interface IMeetingClosedDayRepository
{
    /// <summary>The closed days from <paramref name="first"/> through <paramref name="last"/>.</summary>
    Task<IReadOnlySet<DateOnly>> ListClosedDaysAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken);
}
