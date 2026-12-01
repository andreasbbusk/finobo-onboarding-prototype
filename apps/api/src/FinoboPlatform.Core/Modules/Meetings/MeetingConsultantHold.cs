namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>A time one of our own attempts holds a consultant for: booked, unknown, or reserved and still pending.</summary>
public sealed record MeetingConsultantHold(Guid ConsultantId, MeetingSlot Slot);
