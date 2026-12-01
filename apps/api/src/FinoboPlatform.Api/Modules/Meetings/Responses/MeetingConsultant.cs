using System.Text.Json.Serialization;
using CoreMeetings = FinoboPlatform.Core.Modules.Meetings;

namespace FinoboPlatform.Api.Modules.Meetings.Responses;

/// <summary>The customer consultant the booked meeting is with.</summary>
/// <param name="Photo">A data URI of the consultant's photo, or null when there is none.</param>
public sealed record MeetingConsultant(
    [property: JsonPropertyName("firstName")] string FirstName,
    [property: JsonPropertyName("photo")] string? Photo)
{
    /// <summary>The published shape of a core consultant.</summary>
    internal static MeetingConsultant From(CoreMeetings.MeetingConsultant consultant)
    {
        ArgumentNullException.ThrowIfNull(consultant);

        return new MeetingConsultant(consultant.FirstName, consultant.Photo);
    }
}
