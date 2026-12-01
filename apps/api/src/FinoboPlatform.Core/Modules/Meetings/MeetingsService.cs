using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>Books a meeting on the link unless it overlaps one of the person's, logs the attempt, and hands its caller the invitation and the self-booking to send. See <c>docs/api/modules/meetings.md</c>.</summary>
public sealed partial class MeetingsService(
    IMeetingScheduler scheduler,
    IMeetingBookingRepository attempts,
    IMeetingClosedDayRepository closedDayRepository,
    IFinoboConsultantRepository consultantRepository,
    IMeetingInvitations invitations,
    IHubSpotUpload upload,
    MeetingEmailKey emailKey,
    IIssueReporter issues,
    RequestAnalyticsService analytics,
    TimeProvider clock,
    ILogger<MeetingsService> logger)
{
    private const string SettleFailedIssue = "A booking attempt could not be settled, so its row stays pending";

    private const string ConsultantReadFailedIssue = "A consultant's row could not be read, so the booking is answered without it";

    private const string MeetingLookupFailedIssue = "A booked meeting could not be looked up in its consultant's calendar, so it still refuses the person's time";

    /// <summary>How long a pending attempt may still be running; past it, whether it booked is unknown.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);

    /// <summary>How long an attempt is kept.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    /// <summary>
    /// Books <paramref name="startsAt"/> for <paramref name="attendee"/>, or answers the person's meeting at that time
    /// instead, with one logged attempt either way.
    /// </summary>
    /// <param name="attendee">Who books.</param>
    /// <param name="startsAt">The chosen slot's start.</param>
    /// <param name="placement">Which answer to the economic check led to the booking card, for the booking's PostHog event, when the browser sent it.</param>
    /// <param name="afterAnswer">Takes the invitation's and the self-booking's sends, as one task to run once the caller has answered.</param>
    /// <param name="cancellationToken">The request's cancellation.</param>
    /// <exception cref="AppException">No meeting was confirmed; the scheduler's answer or the guard says why.</exception>
    public async Task<MeetingBooking> BookAsync(
        MeetingAttendee attendee,
        DateTimeOffset startsAt,
        string? placement,
        Action<Func<Task>> afterAnswer,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attendee);
        ArgumentNullException.ThrowIfNull(afterAnswer);

        var now = clock.GetUtcNow();
        var pendingAttempt = new PendingMeetingBooking(
            Guid.NewGuid(), emailKey.Of(attendee.Email), startsAt, now + Lease, now + Retention);

        await attempts.StartAsync(pendingAttempt, cancellationToken);
        var attempt = await AskAndSettleAsync(attendee, pendingAttempt, placement, cancellationToken);

        // The factories give every attempt a booking or a failure; an already booked one read its consultant's row in the reservation.
        var booking = attempt.Booking ?? throw attempt.Failure!;

        // Without the row the reservation's consultant stays, since the HubSpot write takes the meeting's owner from it.
        var answer = booking is { Outcome: MeetingBookingOutcome.Booked, Consultant: { } consultant }
            ? booking with { Consultant = await ConsultantAsync(consultant.Id, cancellationToken) ?? consultant }
            : booking;

        // One task over both, so they run side by side and whatever waits on it, as a graceful shutdown does, waits for both.
        afterAnswer(() => Task.WhenAll(
            InviteAsync(pendingAttempt.Id, attendee.Email, attempt),
            upload.RecordSelfBookingAsync(attendee.Email, answer, pendingAttempt.Id)));

        return answer;
    }

    private async Task<MeetingBookingAttempt> AskAndSettleAsync(
        MeetingAttendee attendee,
        PendingMeetingBooking pendingAttempt,
        string? placement,
        CancellationToken cancellationToken)
    {
        MeetingBookingAttempt attempt;

        try
        {
            attempt = await AskAsync(attendee, pendingAttempt, cancellationToken);
        }
        catch (Exception failure)
        {
            // The scheduler throws only before the booking is sent; left pending, the row would refuse the person.
            var failedAttempt = MeetingBookingAttempt.NotBooked(MeetingBookingStatus.Failed, failure);
            await SettleAsync(pendingAttempt.Id, failedAttempt, pendingAttempt);
            CaptureBookingOutcome(placement, failedAttempt, cancellationToken);
            throw;
        }

        // The reservation that refused an attempt has already recorded it blocked.
        if (attempt.Status != MeetingBookingStatus.Blocked)
        {
            await SettleAsync(pendingAttempt.Id, attempt, pendingAttempt);
        }

        CaptureBookingOutcome(placement, attempt, cancellationToken);

        return attempt;
    }

    private void CaptureBookingOutcome(string? placement, MeetingBookingAttempt attempt, CancellationToken cancellationToken)
    {
        // A failed attempt sent nothing, so with the request cancelled it is the caller leaving; a retry of a booked meeting is no outcome either.
        if ((attempt.Status == MeetingBookingStatus.Failed && cancellationToken.IsCancellationRequested)
            || attempt.Booking?.Outcome == MeetingBookingOutcome.AlreadyBooked)
        {
            return;
        }

        var properties = new Dictionary<string, object>(StringComparer.Ordinal);

        // Not "source": the client stamps that "api" on every server event.
        if (placement is not null)
        {
            properties["placement"] = placement;
        }

        if (attempt.Booking is null)
        {
            properties["reason"] = MeetingBookingStatusText.Of(attempt.Status);
        }

        analytics.Capture(
            attempt.Booking is null ? AnalyticsEvent.CalculatorMeetingBookingFailed : AnalyticsEvent.CalculatorMeetingBooked,
            properties);
    }

    private async Task<MeetingReservationAnswer> ReserveAsync(
        PendingMeetingBooking pendingAttempt,
        MeetingSlot requestedSlot,
        IReadOnlyList<MeetingConsultant> candidates,
        DateTimeOffset readStartedAt,
        CancellationToken cancellationToken)
    {
        var keptUntil = KeptUntil(MeetingBookingStatus.Unknown, requestedSlot.StartsAt, pendingAttempt.ExpiresAt);

        var bookableCandidates = await BookableCandidatesAsync(requestedSlot.StartsAt, candidates, cancellationToken);
        await CancelGoneMeetingsAsync(pendingAttempt.EmailKey, requestedSlot, cancellationToken);
        var choice = await attempts.ReserveAsync(pendingAttempt, requestedSlot, bookableCandidates, readStartedAt, keptUntil, cancellationToken);

        if (choice.OverlappingBooking is { } overlappingBooking)
        {
            return MeetingReservationAnswer.Refused(await AnswerOverlapAsync(overlappingBooking, requestedSlot, cancellationToken));
        }

        return choice.Consultant is { } consultant
            ? MeetingReservationAnswer.Reserved(consultant)
            : MeetingReservationAnswer.Refused(Blocked(MeetingMessages.NoFreeConsultant));
    }

    // Read on every booking. A closed day, or one outside a consultant's dates, offers no consultant, so it is refused
    // as a time with none free is.
    private async Task<IReadOnlyList<MeetingConsultant>> BookableCandidatesAsync(
        DateTimeOffset startsAt,
        IReadOnlyList<MeetingConsultant> candidates,
        CancellationToken cancellationToken)
    {
        var day = MeetingCalendar.DayOf(startsAt);

        if ((await closedDayRepository.ListClosedDaysAsync(day, day, cancellationToken)).Count > 0)
        {
            return [];
        }

        var dates = await consultantRepository.ListBookableDatesAsync([.. candidates.Select(candidate => candidate.Id)], cancellationToken);

        return [.. candidates.Where(candidate => MeetingConsultantDates.AllowBookingAt(dates, candidate.Id, startsAt))];
    }

    // Before the reservation, so no calendar is asked inside its transaction or while it holds the lock.
    private async Task CancelGoneMeetingsAsync(string emailKey, MeetingSlot requestedSlot, CancellationToken cancellationToken)
    {
        foreach (var meeting in await attempts.ListBookedOverlapsAsync(emailKey, requestedSlot, cancellationToken))
        {
            if (await IsGoneAsync(meeting, cancellationToken))
            {
                await attempts.CancelAsync(meeting.AttemptId, cancellationToken);
            }
        }
    }

    // No event is a cancelled or deleted meeting, and another start a moved one. Fail-closed: one not shown gone still refuses.
    private async Task<bool> IsGoneAsync(BookedMeeting meeting, CancellationToken cancellationToken)
    {
        try
        {
            return await scheduler.FindMeetingStartAsync(meeting.ConsultantId, meeting.CalendarEventId, cancellationToken) != meeting.StartsAt;
        }
        catch (BadGatewayException failure)
        {
            LogMeetingLookupFailed(failure);
            issues.CaptureError(
                MeetingLookupFailedIssue,
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["causeType"] = failure.InnerException?.GetType().Name });

            return false;
        }
    }

    // A booked meeting at the same time is this booking retried; any other overlap refuses it.
    private async Task<MeetingBookingAttempt> AnswerOverlapAsync(
        OpenMeetingBooking overlappingBooking,
        MeetingSlot requestedSlot,
        CancellationToken cancellationToken)
    {
        // Fail-closed: an unknown attempt's meeting may exist, and nothing resolves it, so waiting would not help.
        if (overlappingBooking.Status != MeetingBookingStatus.Booked || overlappingBooking.Slot.StartsAt != requestedSlot.StartsAt)
        {
            return Blocked(MeetingMessages.OverlappingMeeting);
        }

        return MeetingBookingAttempt.AlreadyBooked(
            overlappingBooking.Slot, await ConsultantAsync(overlappingBooking.ConsultantId, cancellationToken));
    }

    // None where the consultant has no row or it cannot be read; the meeting is booked either way.
    // Deliberately wide: a throw here would fail a booked meeting's answer, or settle the row the reservation recorded blocked as failed.
    private async Task<MeetingConsultant?> ConsultantAsync(Guid? consultantId, CancellationToken cancellationToken)
    {
        if (consultantId is not { } id)
        {
            return null;
        }

        try
        {
            return await consultantRepository.FindConsultantAsync(id, cancellationToken);
        }
        catch (Exception failure)
        {
            // The repository has already logged a database failure, sanitized, and a caller who left is no failure.
            if (failure is not InternalErrorException && !cancellationToken.IsCancellationRequested)
            {
                LogConsultantReadFailed(failure);
                issues.CaptureError(
                    ConsultantReadFailedIssue,
                    new Dictionary<string, object?>(StringComparer.Ordinal) { ["exceptionType"] = failure.GetType().Name });
            }

            return null;
        }
    }

    // The scheduler sends the booking on its own token, so a caller who left first sent nothing.
    private async Task<MeetingBookingAttempt> AskAsync(
        MeetingAttendee attendee,
        PendingMeetingBooking pendingAttempt,
        CancellationToken cancellationToken)
    {
        try
        {
            return await scheduler.BookAsync(
                pendingAttempt.Id,
                attendee,
                pendingAttempt.StartsAt,
                (requestedSlot, candidates, readStartedAt) => ReserveAsync(pendingAttempt, requestedSlot, candidates, readStartedAt, cancellationToken),
                cancellationToken);
        }
        catch (OperationCanceledException cancelled) when (cancellationToken.IsCancellationRequested)
        {
            return MeetingBookingAttempt.NotBooked(MeetingBookingStatus.Failed, cancelled);
        }
    }

    // Not the request's token: a meeting the scheduler may have booked is recorded even when the caller has left.
    // Deliberately wide: not even a bug here changes the answer, though the row it leaves pending refuses the person for the lease.
    private async Task SettleAsync(Guid attemptId, MeetingBookingAttempt attempt, PendingMeetingBooking pendingAttempt)
    {
        try
        {
            var keptUntil = KeptUntil(attempt.Status, pendingAttempt.StartsAt, pendingAttempt.ExpiresAt);
            await attempts.SettleAsync(attemptId, attempt, keptUntil, CancellationToken.None);
        }
        catch (Exception failure)
        {
            // The repository has already logged a database failure, sanitized.
            if (failure is not InternalErrorException)
            {
                LogSettleFailed(failure);
            }

            issues.CaptureError(
                SettleFailedIssue,
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["exceptionType"] = failure.GetType().Name });
        }
    }

    // After the settle attempt, so the row is normally booked before Exchange mails the customer; the event exists either way.
    // Only a booked attempt carries an event.
    private Task InviteAsync(Guid attemptId, string email, MeetingBookingAttempt attempt) =>
        attempt is { Booking: { CalendarEventId: { } eventId, Consultant: { } consultant } }
            ? invitations.InviteAsync(new CustomerInvitation(attemptId, consultant.Id, eventId, email))
            : Task.CompletedTask;

    private static MeetingBookingAttempt Blocked(string message) =>
        MeetingBookingAttempt.NotBooked(MeetingBookingStatus.Blocked, new ConflictException(message));

    // A meeting that may exist further out than the retention is kept through its day, so the guard still sees it.
    private static DateTimeOffset KeptUntil(MeetingBookingStatus status, DateTimeOffset startsAt, DateTimeOffset retained)
    {
        if (status is not (MeetingBookingStatus.Booked or MeetingBookingStatus.Unknown))
        {
            return retained;
        }

        var meetingDay = MeetingCalendar.DayOf(startsAt);

        // The day's last tick, not the next midnight, which the calendar's last day does not have.
        var dayEnd = MeetingCalendar.AtLocal(meetingDay.ToDateTime(TimeOnly.MaxValue));

        return dayEnd > retained ? dayEnd : retained;
    }

    [LoggerMessage(EventId = 82, Level = LogLevel.Error, Message = SettleFailedIssue)]
    private partial void LogSettleFailed(Exception failure);

    [LoggerMessage(EventId = 83, Level = LogLevel.Warning, Message = ConsultantReadFailedIssue)]
    private partial void LogConsultantReadFailed(Exception failure);

    [LoggerMessage(EventId = 111, Level = LogLevel.Warning, Message = MeetingLookupFailedIssue)]
    private partial void LogMeetingLookupFailed(Exception failure);
}
