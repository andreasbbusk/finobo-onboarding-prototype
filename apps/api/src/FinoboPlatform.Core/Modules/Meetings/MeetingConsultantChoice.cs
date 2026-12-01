namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>How the attempt log answered a reservation: the consultant it chose, or why it chose none.</summary>
public sealed record MeetingConsultantChoice
{
    private MeetingConsultantChoice(MeetingConsultant? consultant, OpenMeetingBooking? overlappingBooking)
    {
        Consultant = consultant;
        OverlappingBooking = overlappingBooking;
    }

    /// <summary>Every candidate was taken at the time.</summary>
    public static MeetingConsultantChoice NoneFree { get; } = new(consultant: null, overlappingBooking: null);

    /// <summary>The first candidate free at the time, now the attempt's; null where none was chosen.</summary>
    public MeetingConsultant? Consultant { get; }

    /// <summary>The person's open booking that blocked the attempt; null where none overlaps.</summary>
    public OpenMeetingBooking? OverlappingBooking { get; }

    /// <summary>The attempt now holds <paramref name="consultant"/>.</summary>
    public static MeetingConsultantChoice Chosen(MeetingConsultant consultant) => new(consultant, overlappingBooking: null);

    /// <summary>The person's <paramref name="overlappingBooking"/> blocked the attempt before any consultant was chosen.</summary>
    public static MeetingConsultantChoice BlockedBy(OpenMeetingBooking overlappingBooking) => new(consultant: null, overlappingBooking);
}
