using System.Text.Json.Serialization;

namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>How a booking request ended when it ended with a meeting.</summary>
public enum MeetingBookingOutcome
{
    /// <summary>This request booked the meeting.</summary>
    [JsonStringEnumMemberName("booked")]
    Booked,

    /// <summary>The person already had a meeting at the requested start, which is returned instead.</summary>
    [JsonStringEnumMemberName("already_booked")]
    AlreadyBooked,
}
