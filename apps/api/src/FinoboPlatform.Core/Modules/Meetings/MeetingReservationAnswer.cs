namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>What a reservation answers the scheduler: the consultant to book with, or the attempt that answers the booking instead.</summary>
public sealed record MeetingReservationAnswer
{
    private MeetingReservationAnswer(MeetingConsultant? consultant, MeetingBookingAttempt? refusal)
    {
        Consultant = consultant;
        Refusal = refusal;
    }

    /// <summary>Who the meeting is booked with; null where the reservation refused it.</summary>
    public MeetingConsultant? Consultant { get; }

    /// <summary>The attempt that answers the booking instead; null where the time is reserved.</summary>
    public MeetingBookingAttempt? Refusal { get; }

    /// <summary>The time is reserved with <paramref name="consultant"/>.</summary>
    public static MeetingReservationAnswer Reserved(MeetingConsultant consultant) => new(consultant, refusal: null);

    /// <summary>Nothing is reserved, and <paramref name="refusal"/> answers the booking.</summary>
    public static MeetingReservationAnswer Refused(MeetingBookingAttempt refusal) => new(consultant: null, refusal);
}
