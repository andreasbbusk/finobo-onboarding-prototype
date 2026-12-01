namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>How a booking attempt ended, as <c>platform.meeting_booking</c> records it.</summary>
public enum MeetingBookingStatus
{
    /// <summary>The scheduler booked the meeting.</summary>
    Booked,

    /// <summary>The scheduler refused the booking, so nothing was booked.</summary>
    Rejected,

    /// <summary>The booking was never sent, or never reached the scheduler, so nothing was booked.</summary>
    Failed,

    /// <summary>The scheduler never confirmed the booking, so the meeting may exist.</summary>
    Unknown,

    /// <summary>The person's other attempts, or those holding every consultant, refused it before it was sent, so nothing was booked.</summary>
    Blocked,

    /// <summary>The booked meeting was cancelled or moved in its consultant's calendar, so it holds no one.</summary>
    Cancelled,
}
