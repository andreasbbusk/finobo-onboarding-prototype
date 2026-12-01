namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>The text a <see cref="MeetingBookingStatus"/> is stored and reported as.</summary>
public static class MeetingBookingStatusText
{
    /// <summary>The member's name in lowercase, as the check constraint on <c>platform.meeting_booking</c> spells each status.</summary>
    public static string Of(MeetingBookingStatus status) => status.ToString().ToLowerInvariant();
}
