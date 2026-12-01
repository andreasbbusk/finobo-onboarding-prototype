namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>A booked meeting's customer, to be put on its event in the consultant's calendar.</summary>
/// <param name="BookingId">The booking attempt's id, which the event was created under.</param>
/// <param name="ConsultantId">The Entra object id of the consultant whose calendar holds the event.</param>
public sealed record CustomerInvitation(Guid BookingId, Guid ConsultantId, string CalendarEventId, string Email);
