namespace FinoboPlatform.Api.Modules.Meetings;

/// <summary>The meetings module's settings.</summary>
public sealed class MeetingsOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Meetings";

    /// <summary>
    /// Bound from <c>Meetings:EmailKeySecret</c>, the key each booking attempt's email is hashed with. A revision
    /// that reads a vault does not start without it; any other host without it answers every booking 500.
    /// </summary>
    public string? EmailKeySecret { get; set; }
}
