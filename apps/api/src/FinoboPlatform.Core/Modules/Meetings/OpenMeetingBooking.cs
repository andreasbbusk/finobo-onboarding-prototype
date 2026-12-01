namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>An attempt of the person's whose meeting exists or may exist, and overlaps the one asked for.</summary>
/// <param name="Status">Booked, or unknown where the meeting may exist.</param>
/// <param name="Slot">The time its reservation stored.</param>
/// <param name="ConsultantId">The consultant its reservation chose.</param>
public sealed record OpenMeetingBooking(MeetingBookingStatus Status, MeetingSlot Slot, Guid? ConsultantId);
