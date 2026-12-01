namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>A consultant and the half hours their calendar is free at in one month.</summary>
/// <param name="FreeStarts">The start of each free half hour.</param>
public sealed record MeetingConsultantFreeTimes(MeetingConsultant Consultant, IReadOnlySet<DateTimeOffset> FreeStarts);
