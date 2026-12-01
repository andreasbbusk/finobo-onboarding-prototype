namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>A booked meeting of the person's that overlaps the time asked for, with its event in its consultant's calendar.</summary>
public sealed record BookedMeeting(Guid AttemptId, DateTimeOffset StartsAt, Guid ConsultantId, string CalendarEventId);
