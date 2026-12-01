using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Meetings;

namespace FinoboPlatform.Api.Modules.Meetings.Responses;

/// <summary>The person's booked meeting. Every outcome without one is an error envelope.</summary>
/// <param name="Outcome"><c>booked</c> by this request, or <c>already_booked</c> before it.</param>
/// <param name="StartsAt">When the booked meeting starts: the requested time.</param>
/// <param name="EndsAt">When the booked meeting ends.</param>
/// <param name="Consultant">Who the meeting is with, or null where no consultant is known; the meeting is booked either way.</param>
public sealed record BookMeetingResponse(
    [property: JsonPropertyName("outcome")] MeetingBookingOutcome Outcome,
    [property: JsonPropertyName("startsAt")] DateTimeOffset StartsAt,
    [property: JsonPropertyName("endsAt")] DateTimeOffset EndsAt,
    [property: JsonPropertyName("consultant")] MeetingConsultant? Consultant)
{
    /// <summary>The published shape of a core booking.</summary>
    internal static BookMeetingResponse From(MeetingBooking booking)
    {
        ArgumentNullException.ThrowIfNull(booking);

        return new BookMeetingResponse(
            booking.Outcome,
            booking.Slot.StartsAt,
            booking.Slot.EndsAt,
            booking.Consultant is { } consultant ? MeetingConsultant.From(consultant) : null);
    }
}
