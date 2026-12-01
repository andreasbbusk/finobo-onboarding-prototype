namespace FinoboPlatform.Api.Modules.Meetings;

/// <summary>
/// The paths, the tag and the operation ids this module publishes. An operation id names
/// the client's route constant: <c>bookMeeting</c> becomes <c>BOOK_MEETING_ROUTE</c>.
/// </summary>
internal static class MeetingsRoutes
{
    /// <summary>The module's route prefix.</summary>
    internal const string Meetings = "/meetings";

    /// <summary>The OpenAPI tag every route here carries.</summary>
    internal const string Tag = "meetings";

    /// <summary>The meeting link's free times for one month.</summary>
    internal const string Slots = "/slots";

    /// <summary>A booking of one of those times.</summary>
    internal const string Book = "/book";

    /// <summary>Operation id for <c>GET /meetings/slots</c>.</summary>
    internal const string GetSlotsOperation = "getMeetingSlots";

    /// <summary>Operation id for <c>POST /meetings/book</c>.</summary>
    internal const string BookOperation = "bookMeeting";
}
