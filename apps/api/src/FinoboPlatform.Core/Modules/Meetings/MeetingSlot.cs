namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>One bookable time on the meeting link, in the meeting calendar's zone.</summary>
public sealed record MeetingSlot(DateTimeOffset StartsAt, DateTimeOffset EndsAt);
