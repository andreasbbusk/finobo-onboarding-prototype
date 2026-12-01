namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>A booked meeting to log on the contact, its HubSpot properties built in the request that booked it.</summary>
/// <param name="CalendarEventId">The Graph event's id, which HubSpot keeps as the meeting's unique id.</param>
/// <param name="ConsultantId">The consultant's Entra object id, which their stored HubSpot owner id is kept under.</param>
internal sealed record MeetingWrite(string CalendarEventId, IReadOnlyDictionary<string, string> Properties, Guid? ConsultantId);
