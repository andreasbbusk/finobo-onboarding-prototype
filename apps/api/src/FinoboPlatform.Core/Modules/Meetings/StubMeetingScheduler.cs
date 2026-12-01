using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>Fixed, plausible slots and bookings that call and store nothing, until a real scheduler replaces it.</summary>
public sealed class StubMeetingScheduler(TimeProvider clock) : IMeetingScheduler
{
    private const int SlotDays = 3;

    private static readonly TimeOnly[] StartTimes = [new(10, 0), new(13, 30)];

    private static readonly MeetingConsultant[] Consultants =
    [
        new(new Guid("6f1c2a4e-8b3d-4c5a-9e7f-1a2b3c4d5e01"), "Dennis"),
        new(new Guid("6f1c2a4e-8b3d-4c5a-9e7f-1a2b3c4d5e02"), "Louise"),
    ];

    // Its calendar never shows a booking, so every booked attempt must hold its consultant, as one settled after the read does.
    private static readonly DateTimeOffset ReadStartedAt = DateTimeOffset.MinValue;

    /// <summary>Both consultants, free at two times on each of the first three days left in the month.</summary>
    public Task<MeetingFreeTimes> GetFreeTimesAsync(DateOnly month, CancellationToken cancellationToken)
    {
        var tomorrow = MeetingCalendar.DayOf(clock.GetUtcNow()).AddDays(1);
        var first = month > tomorrow ? month : tomorrow;

        IReadOnlySet<DateTimeOffset> freeStarts = MeetingCalendar.Days(first, month.AddMonths(1))
            .Take(SlotDays)
            .SelectMany(day => StartTimes.Select(time => MeetingCalendar.AtLocal(day.ToDateTime(time))))
            .ToHashSet();

        return Task.FromResult(new MeetingFreeTimes(
            ReadStartedAt, [.. Consultants.Select(consultant => new MeetingConsultantFreeTimes(consultant, freeStarts))]));
    }

    /// <summary>Two fixed consultants.</summary>
    public Task<IReadOnlyList<MeetingConsultant>> GetConsultantsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MeetingConsultant>>(Consultants);

    /// <summary>No photo: the two consultants have none.</summary>
    public Task<string?> GetPhotoAsync(Guid consultantId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    /// <summary>None: it books into no calendar, so its bookings have no event to find.</summary>
    public Task<DateTimeOffset?> FindMeetingStartAsync(Guid consultantId, string calendarEventId, CancellationToken cancellationToken) =>
        Task.FromResult<DateTimeOffset?>(null);

    /// <summary>The requested time, booked with whichever of the two consultants the reservation chose.</summary>
    public async Task<MeetingBookingAttempt> BookAsync(
        Guid attemptId,
        MeetingAttendee attendee,
        DateTimeOffset startsAt,
        Func<MeetingSlot, IReadOnlyList<MeetingConsultant>, DateTimeOffset, Task<MeetingReservationAnswer>> reserve,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reserve);

        var slot = MeetingHours.SlotAt(MeetingCalendar.InZone(startsAt));
        var answer = await reserve(slot, Consultants, ReadStartedAt);

        return answer.Refusal
            ?? MeetingBookingAttempt.Booked(new MeetingBooking(MeetingBookingOutcome.Booked, slot, answer.Consultant));
    }
}
