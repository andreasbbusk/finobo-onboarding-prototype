namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>A consultant whose calendar free/busy answered in error or not at all, so they count as busy.</summary>
/// <param name="ConsultantId">The consultant's Entra object id.</param>
/// <param name="Reason">Graph's <c>responseCode</c>, <see cref="GraphMeetingScheduler.NoEntry"/> or <see cref="GraphMeetingScheduler.MailboxRefused"/>.</param>
/// <param name="GraphMessage">Graph's message on an entry in error, which can name the consultant; null otherwise.</param>
internal sealed record UnansweredCalendar(Guid ConsultantId, string? Reason, string? GraphMessage);
