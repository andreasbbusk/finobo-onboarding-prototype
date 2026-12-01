namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>Each consultant's free half hours in one month, and when the calendar read they come from began.</summary>
/// <param name="ReadStartedAt">A booking settled after it may not show in the free times yet.</param>
public sealed record MeetingFreeTimes(DateTimeOffset ReadStartedAt, IReadOnlyList<MeetingConsultantFreeTimes> Consultants);
