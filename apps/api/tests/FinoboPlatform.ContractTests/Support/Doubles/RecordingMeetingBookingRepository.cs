using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for <c>platform.meeting_booking</c>, keeping every attempt started and settled.</summary>
internal sealed class RecordingMeetingBookingRepository : IMeetingBookingRepository
{
    private readonly List<PendingMeetingBooking> _started = [];

    private readonly List<MeetingBookingAttempt> _settled = [];

    /// <summary>Every attempt started, in order.</summary>
    internal IReadOnlyList<PendingMeetingBooking> Started => _started;

    /// <summary>Every attempt settled, in order.</summary>
    internal IReadOnlyList<MeetingBookingAttempt> Settled => _settled;

    /// <summary>Set to make every settle fail instead of keeping the attempt.</summary>
    internal Exception? SettleFailure { get; set; }

    /// <summary>Set to block every attempt's reservation with this open booking.</summary>
    internal OpenMeetingBooking? OpenBooking { get; set; }

    /// <summary>Keeps the attempt.</summary>
    public Task StartAsync(PendingMeetingBooking pendingAttempt, CancellationToken cancellationToken)
    {
        _started.Add(pendingAttempt);

        return Task.CompletedTask;
    }

    /// <summary>Reserves every meeting with the first candidate, blocks it with <see cref="OpenBooking"/> where one is set, or finds none free without a candidate.</summary>
    public Task<MeetingConsultantChoice> ReserveAsync(
        PendingMeetingBooking pendingAttempt,
        MeetingSlot requestedSlot,
        IReadOnlyList<MeetingConsultant> candidates,
        DateTimeOffset readStartedAt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken) =>
        Task.FromResult(OpenBooking is not null ? MeetingConsultantChoice.BlockedBy(OpenBooking)
            : candidates is [var first, ..] ? MeetingConsultantChoice.Chosen(first)
            : MeetingConsultantChoice.NoneFree);

    /// <summary>No consultant is held.</summary>
    public Task<IReadOnlyList<MeetingConsultantHold>> ListHoldsAsync(
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateTimeOffset readStartedAt,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MeetingConsultantHold>>([]);

    /// <summary>None, so no calendar is asked.</summary>
    public Task<IReadOnlyList<BookedMeeting>> ListBookedOverlapsAsync(string emailKey, MeetingSlot requestedSlot, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BookedMeeting>>([]);

    /// <summary>Never asked, since no booked meeting is listed.</summary>
    public Task CancelAsync(Guid attemptId, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>Keeps the attempt, or fails with <see cref="SettleFailure"/>.</summary>
    public Task SettleAsync(
        Guid attemptId,
        MeetingBookingAttempt attempt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        if (SettleFailure is not null)
        {
            return Task.FromException(SettleFailure);
        }

        _settled.Add(attempt);

        return Task.CompletedTask;
    }
}
