namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>The HubSpot meeting properties a self-booking sets.</summary>
internal static class MeetingPropertyNames
{
    /// <summary>The property a meeting is upserted on, so a redelivered write finds the meeting it made.</summary>
    internal const string UniqueId = "hs_unique_id";
    /// <summary>Required: HubSpot refuses a meeting without it.</summary>
    internal const string Timestamp = "hs_timestamp";
    internal const string StartTime = "hs_meeting_start_time";
    internal const string EndTime = "hs_meeting_end_time";
    internal const string Title = "hs_meeting_title";
    internal const string Outcome = "hs_meeting_outcome";
    internal const string ActivityType = "hs_activity_type";
}
