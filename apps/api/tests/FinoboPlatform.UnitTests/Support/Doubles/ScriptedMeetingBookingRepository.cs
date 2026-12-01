using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>An attempt log that answers only which consultants its attempts hold, with <paramref name="holds"/>.</summary>
internal sealed class ScriptedMeetingBookingRepository(params MeetingConsultantHold[] holds) : IMeetingBookingRepository
{
    /// <summary>The window the holds were last read over.</summary>
    internal (DateTimeOffset StartsAt, DateTimeOffset EndsAt)? HoldsWindow { get; private set; }

    /// <summary>The calendar read's start the holds were last read against.</summary>
    internal DateTimeOffset? HoldsReadStartedAt { get; private set; }

    /// <summary>The scripted holds, whatever the window and the read.</summary>
    public Task<IReadOnlyList<MeetingConsultantHold>> ListHoldsAsync(
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateTimeOffset readStartedAt,
        CancellationToken cancellationToken)
    {
        HoldsWindow = (startsAt, endsAt);
        HoldsReadStartedAt = readStartedAt;

        return Task.FromResult<IReadOnlyList<MeetingConsultantHold>>(holds);
    }

    /// <summary>Not part of a free-times read.</summary>
    public Task StartAsync(PendingMeetingBooking pendingAttempt, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    /// <summary>Not part of a free-times read.</summary>
    public Task<MeetingConsultantChoice> ReserveAsync(
        PendingMeetingBooking pendingAttempt,
        MeetingSlot requestedSlot,
        IReadOnlyList<MeetingConsultant> candidates,
        DateTimeOffset readStartedAt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    /// <summary>Not part of a free-times read.</summary>
    public Task<IReadOnlyList<BookedMeeting>> ListBookedOverlapsAsync(string emailKey, MeetingSlot requestedSlot, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    /// <summary>Not part of a free-times read.</summary>
    public Task CancelAsync(Guid attemptId, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>Not part of a free-times read.</summary>
    public Task SettleAsync(Guid attemptId, MeetingBookingAttempt attempt, DateTimeOffset expiresAt, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
