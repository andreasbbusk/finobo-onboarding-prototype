namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>How one booking request to the meeting link ended: the meeting, or the error that answers it instead.</summary>
public sealed record MeetingBookingAttempt
{
    private MeetingBookingAttempt(MeetingBookingStatus status, MeetingBooking? booking, Exception? failure, int? httpStatus)
    {
        Status = status;
        Booking = booking;
        Failure = failure;
        HttpStatus = httpStatus;
    }

    /// <summary>How the attempt is logged.</summary>
    public MeetingBookingStatus Status { get; }

    /// <summary>The meeting; null where none was confirmed.</summary>
    public MeetingBooking? Booking { get; }

    /// <summary>What ends the request where no meeting was confirmed: its error answer, or the caller's cancellation.</summary>
    public Exception? Failure { get; }

    /// <summary>The scheduler's HTTP status, where a failed call answered with one.</summary>
    public int? HttpStatus { get; }

    /// <summary>An attempt that booked <paramref name="booking"/>.</summary>
    public static MeetingBookingAttempt Booked(MeetingBooking booking) =>
        new(MeetingBookingStatus.Booked, booking, failure: null, httpStatus: null);

    /// <summary>An attempt blocked by the person's meeting at the same time, which answers it as already booked.</summary>
    public static MeetingBookingAttempt AlreadyBooked(MeetingSlot slot, MeetingConsultant? consultant) =>
        new(
            MeetingBookingStatus.Blocked,
            new MeetingBooking(MeetingBookingOutcome.AlreadyBooked, slot, consultant),
            failure: null,
            httpStatus: null);

    /// <summary>An attempt with no confirmed meeting, answered with <paramref name="failure"/>.</summary>
    public static MeetingBookingAttempt NotBooked(
        MeetingBookingStatus status,
        Exception failure,
        int? httpStatus = null) =>
        new(status, booking: null, failure, httpStatus);
}
