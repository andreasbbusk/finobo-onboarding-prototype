using System.Globalization;

namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>A day the way a HubSpot date property takes it.</summary>
internal static class ContactDate
{
    /// <summary>Midnight UTC of <paramref name="day"/> in epoch milliseconds.</summary>
    internal static string MidnightUtc(DateOnly day) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
            .ToUnixTimeMilliseconds()
            .ToString(CultureInfo.InvariantCulture);
}
