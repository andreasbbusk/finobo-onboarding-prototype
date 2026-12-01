namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>What the meetings module's refusals reach the client with.</summary>
public static class MeetingMessages
{
    /// <summary>400: the booking's consents do not grant <c>marketing_information</c>.</summary>
    public const string MarketingConsentRequired = "Booking a meeting requires marketing consent";

    /// <summary>409: the person has, or may have, a meeting at an overlapping time.</summary>
    public const string OverlappingMeeting = "A meeting at an overlapping time is booked, or may be";

    /// <summary>409: every consultant has, or may have, a meeting at an overlapping time.</summary>
    public const string NoFreeConsultant = "No consultant is free at the requested time";

    /// <summary>502: the consultants or their calendars could not be read.</summary>
    public const string CalendarReadFailed = "The consultants' calendars could not be read";

    /// <summary>502: the consultant's calendar refused the meeting, so nothing was booked.</summary>
    public const string BookingRefused = "The consultant's calendar refused the meeting";

    /// <summary>502: the API got no token for the consultant's calendar, so the meeting was never sent.</summary>
    public const string BookingNotSent = "The meeting could not be sent to the consultant's calendar, so nothing was booked";

    /// <summary>504: the meeting was sent to the consultant's calendar and never confirmed, so it may exist.</summary>
    public const string BookingNotConfirmed = "The consultant's calendar did not confirm the meeting";
}
