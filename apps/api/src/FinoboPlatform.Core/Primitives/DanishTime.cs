namespace FinoboPlatform.Core.Primitives;

/// <summary>The time zone a Danish calendar day is reckoned in.</summary>
public static class DanishTime
{
    /// <summary>The IANA zone id.</summary>
    public const string ZoneId = "Europe/Copenhagen";

    /// <summary>The zone.</summary>
    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById(ZoneId);
}
