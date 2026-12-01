using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Modules.Meetings.Interfaces;

/// <summary>The meeting link: its free times, its consultants, and a booking of one. See <c>docs/api/modules/meetings.md</c>.</summary>
public interface IMeetingScheduler
{
    /// <summary>Each consultant and the half hours they are free at in the opening hours of the month starting <paramref name="month"/>.</summary>
    Task<MeetingFreeTimes> GetFreeTimesAsync(DateOnly month, CancellationToken cancellationToken);

    /// <summary>Every customer consultant a meeting can be booked with.</summary>
    Task<IReadOnlyList<MeetingConsultant>> GetConsultantsAsync(CancellationToken cancellationToken);

    /// <summary>A data URI of the consultant's photo; null where they have none.</summary>
    /// <exception cref="BadGatewayException">Graph answered anything but an image or a 404, or did not answer: no token, a lost connection or the deadline.</exception>
    Task<string?> GetPhotoAsync(Guid consultantId, CancellationToken cancellationToken);

    /// <summary>The start of the event <paramref name="calendarEventId"/> in the consultant's calendar; null where it has no such event, as after a cancellation.</summary>
    /// <exception cref="BadGatewayException">The calendar failed, or did not answer within the read's deadline.</exception>
    Task<DateTimeOffset?> FindMeetingStartAsync(Guid consultantId, string calendarEventId, CancellationToken cancellationToken);

    /// <summary>
    /// Books <paramref name="startsAt"/> for <paramref name="attendee"/>. An attempt without a meeting carries the
    /// <c>AppException</c> that answers it, as <c>docs/api/modules/meetings.md</c> lists them. The booking is sent
    /// without <paramref name="cancellationToken"/>, so a cancellation only ever ends an attempt that sent nothing.
    /// </summary>
    /// <param name="attemptId">The attempt's id, which the booking is sent under, so a resend books nothing twice.</param>
    /// <param name="reserve">
    /// Asked with the meeting on the link's length, the consultants free at it, best first, and when the read of their
    /// calendars began, before it is sent. The meeting is booked at that time with the consultant it returns, and a
    /// refusal it returns answers instead.
    /// </param>
    Task<MeetingBookingAttempt> BookAsync(
        Guid attemptId,
        MeetingAttendee attendee,
        DateTimeOffset startsAt,
        Func<MeetingSlot, IReadOnlyList<MeetingConsultant>, DateTimeOffset, Task<MeetingReservationAnswer>> reserve,
        CancellationToken cancellationToken);
}
