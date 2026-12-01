using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>A meeting link that answers every booking with one attempt, and has no free times and one consultant.</summary>
internal sealed class ScriptedMeetingScheduler(MeetingBookingAttempt attempt) : IMeetingScheduler
{
    private readonly List<MeetingAttendee> _attendees = [];

    /// <summary>The link's one consultant, offered for every booking.</summary>
    internal static MeetingConsultant Consultant { get; } = new(Guid.NewGuid(), "Dennis");

    /// <summary>Every attendee a booking was sent for, in order.</summary>
    internal IReadOnlyList<MeetingAttendee> Attendees => _attendees;

    /// <summary>No free times.</summary>
    public Task<MeetingFreeTimes> GetFreeTimesAsync(DateOnly month, CancellationToken cancellationToken) =>
        Task.FromResult(new MeetingFreeTimes(DateTimeOffset.MinValue, []));

    /// <summary>The one consultant.</summary>
    public Task<IReadOnlyList<MeetingConsultant>> GetConsultantsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MeetingConsultant>>([Consultant]);

    /// <summary>Not part of a booking, which answers the photo from the consultant's row.</summary>
    public Task<string?> GetPhotoAsync(Guid consultantId, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>Not part of a booking here, whose attempt log lists no booked meeting.</summary>
    public Task<DateTimeOffset?> FindMeetingStartAsync(Guid consultantId, string calendarEventId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    /// <summary>Once the half hour at <paramref name="startsAt"/> is reserved, records the attendee and answers the scripted attempt.</summary>
    public async Task<MeetingBookingAttempt> BookAsync(
        Guid attemptId,
        MeetingAttendee attendee,
        DateTimeOffset startsAt,
        Func<MeetingSlot, IReadOnlyList<MeetingConsultant>, DateTimeOffset, Task<MeetingReservationAnswer>> reserve,
        CancellationToken cancellationToken)
    {
        if ((await reserve(new MeetingSlot(startsAt, startsAt.AddMinutes(30)), [Consultant], DateTimeOffset.MinValue)).Refusal is { } refusal)
        {
            return refusal;
        }

        _attendees.Add(attendee);

        return attempt;
    }
}
