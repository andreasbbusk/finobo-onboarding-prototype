using System.Text.Json.Serialization;
using CoreMeetings = FinoboPlatform.Core.Modules.Meetings;

namespace FinoboPlatform.Api.Modules.Meetings.Responses;

/// <summary>One bookable time on the meeting link.</summary>
/// <param name="StartsAt">When the meeting starts, with the zone's offset.</param>
/// <param name="EndsAt">When it ends. The link's one meeting length after the start.</param>
public sealed record MeetingSlot(
    [property: JsonPropertyName("startsAt")] DateTimeOffset StartsAt,
    [property: JsonPropertyName("endsAt")] DateTimeOffset EndsAt)
{
    /// <summary>The published shape of a core slot.</summary>
    internal static MeetingSlot From(CoreMeetings.MeetingSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        return new MeetingSlot(slot.StartsAt, slot.EndsAt);
    }
}
