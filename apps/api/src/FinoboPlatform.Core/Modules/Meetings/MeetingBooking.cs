namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>The person's meeting after a booking request, and whether that request made it.</summary>
/// <param name="Consultant">Who the meeting is with; null where the scheduler did not say.</param>
/// <param name="CalendarEventId">The meeting's event in the consultant's calendar; null where the scheduler has none, and on an already booked answer.</param>
public sealed record MeetingBooking(
    MeetingBookingOutcome Outcome,
    MeetingSlot Slot,
    MeetingConsultant? Consultant,
    string? CalendarEventId = null);
