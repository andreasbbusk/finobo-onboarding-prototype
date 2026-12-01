using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Meetings;
using CoreMeetings = FinoboPlatform.Core.Modules.Meetings;

namespace FinoboPlatform.Api.Modules.Meetings.Responses;

/// <summary>The meeting link's free times in one month.</summary>
/// <param name="TimeZone">The IANA zone the month and the times are in: <c>Europe/Copenhagen</c>.</param>
/// <param name="Slots">The free times, earliest first. Empty when the month has none left.</param>
public sealed record GetMeetingSlotsResponse(
    [property: JsonPropertyName("timeZone")] string TimeZone,
    [property: JsonPropertyName("slots")] IReadOnlyList<MeetingSlot> Slots)
{
    /// <summary>The published shape of a month's core slots.</summary>
    internal static GetMeetingSlotsResponse From(IEnumerable<CoreMeetings.MeetingSlot> slots) =>
        new(MeetingCalendar.TimeZoneId, [.. slots.Select(MeetingSlot.From)]);
}
