namespace FinoboPlatform.Core.Modules.Meetings.Interfaces;

/// <summary><c>platform.meeting_booking</c>: one row per booking attempt. See <c>docs/api/modules/meetings.md</c>.</summary>
public interface IMeetingBookingRepository
{
    /// <summary>Records <paramref name="pendingAttempt"/> as pending, or as blocked while another attempt of the person's is.</summary>
    /// <exception cref="Errors.InProgressException">The attempt was blocked.</exception>
    Task StartAsync(PendingMeetingBooking pendingAttempt, CancellationToken cancellationToken);

    /// <summary>
    /// Reserves <paramref name="requestedSlot"/> for <paramref name="pendingAttempt"/> with the first of
    /// <paramref name="candidates"/> no attempt holds at that time, or records the attempt blocked by the person's open
    /// booking it overlaps, or by every candidate being taken.
    /// </summary>
    /// <param name="readStartedAt">When the read of the candidates' calendars began; a booked attempt settled well before it is left to that read.</param>
    /// <param name="expiresAt">Until when the reserved attempt is kept, should it never be settled.</param>
    Task<MeetingConsultantChoice> ReserveAsync(
        PendingMeetingBooking pendingAttempt,
        MeetingSlot requestedSlot,
        IReadOnlyList<MeetingConsultant> candidates,
        DateTimeOffset readStartedAt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken);

    /// <summary>
    /// Every time an <c>unknown</c>, a reserved <c>pending</c>, or a <c>booked</c> attempt settled too late for the read begun at
    /// <paramref name="readStartedAt"/> to show holds its consultant for, overlapping <paramref name="startsAt"/> to <paramref name="endsAt"/>.
    /// </summary>
    Task<IReadOnlyList<MeetingConsultantHold>> ListHoldsAsync(
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateTimeOffset readStartedAt,
        CancellationToken cancellationToken);

    /// <summary>The person's booked meetings that overlap <paramref name="requestedSlot"/> and have an event in a consultant's calendar.</summary>
    Task<IReadOnlyList<BookedMeeting>> ListBookedOverlapsAsync(string emailKey, MeetingSlot requestedSlot, CancellationToken cancellationToken);

    /// <summary>Records the booked attempt <paramref name="attemptId"/> cancelled, so it holds no one.</summary>
    Task CancelAsync(Guid attemptId, CancellationToken cancellationToken);

    /// <summary>Records how the attempt <paramref name="attemptId"/> ended and releases its lease.</summary>
    /// <param name="expiresAt">Until when the settled attempt is kept.</param>
    Task SettleAsync(Guid attemptId, MeetingBookingAttempt attempt, DateTimeOffset expiresAt, CancellationToken cancellationToken);
}
