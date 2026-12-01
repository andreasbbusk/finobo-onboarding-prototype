using System.Text.Json.Nodes;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.HubSpotUpload.Writes;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Meetings;

/// <summary>The attempt id the link books under, the consultants within their dates, the customer's invitation, and the consultant's row behind an answer, which may fail without failing it.</summary>
public sealed class MeetingsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.FromHours(1));

    private static readonly MeetingAttendee Attendee = new("Åse", "Bjørnholm", "booker@finobo.dk", "+4522334455", HasMarketingConsent: true);

    private static readonly MeetingConsultant Consultant = new(Guid.Parse("0b1c2d3e-0000-4000-8000-000000000002"), "Louise");

    /// <summary>The consultant's row, named apart from the link's consultant, so an answer named by the link shows.</summary>
    private static readonly MeetingConsultant ConsultantRow = new(Consultant.Id, "Lou", Photo: "data:image/png;base64,cGhvdG8=");

    private static readonly MeetingSlot Slot = new(Now.AddDays(1), Now.AddDays(1) + MeetingHours.Length);

    private static readonly MeetingBookingAttempt BookedAttempt =
        MeetingBookingAttempt.Booked(new MeetingBooking(MeetingBookingOutcome.Booked, Slot, Consultant, "AAMkAGI1AAAt9AHjAAA="));

    // Still 9 November in UTC, so a day taken in UTC would miss the consultant's dates by one.
    private static readonly DateTimeOffset JustAfterMidnight = new(2026, 11, 10, 0, 30, 0, TimeSpan.FromHours(1));

    private static readonly StubMeetingScheduler Stub = new(new ManualClock(Now));

    // Shorter than the send timeout, so a timeout that runs on the real clock fails here rather than passing late.
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(2);

    // The sends each booking hands over to run once it has answered, which a test runs when it is ready.
    private readonly List<Func<Task>> _afterAnswer = [];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // The link fails if asked for a consultant or a photo; without a row, a booked answer keeps the reservation's consultant.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task The_answer_takes_the_consultants_first_name_and_photo_from_their_row_without_asking_the_link(
        bool alreadyBooked,
        bool hasRow)
    {
        var consultants = ScriptedFinoboConsultantRepository.Bookable(Consultant.Id);
        if (hasRow)
        {
            consultants.Consultants[Consultant.Id] = ConsultantRow;
        }

        var answer = await Service(new ReservingLink(), new ManualClock(Now), new RecordingLogger<MeetingsService>(), AttemptLog(alreadyBooked), consultants: consultants)
            .BookAsync(Attendee, Slot.StartsAt, placement: null, _afterAnswer.Add, Cancellation);

        MeetingConsultant? expected = hasRow ? ConsultantRow : alreadyBooked ? null : Consultant;
        Assert.Equal((alreadyBooked ? MeetingBookingOutcome.AlreadyBooked : MeetingBookingOutcome.Booked, expected), (answer.Outcome, answer.Consultant));
    }

    // The HubSpot write takes the meeting's owner from the answer. The repository logs a database failure itself, and a
    // caller who left is no failure, so only a bug is reported.
    [Theory]
    [InlineData("bug", 1)]
    [InlineData("database", 0)]
    [InlineData("caller left", 0)]
    public async Task A_row_that_cannot_be_read_leaves_the_booked_meeting_its_consultant_through_to_the_hubspot_write(string failure, int reported)
    {
        var logger = new RecordingLogger<MeetingsService>();
        var issues = new RecordingIssueReporter();
        var consultants = ScriptedFinoboConsultantRepository.Bookable(Consultant.Id);
        consultants.ConsultantFailure = failure switch
        {
            "bug" => new InvalidOperationException(),
            "database" => new InternalErrorException(),
            _ => new OperationCanceledException(),
        };

        var answer = await Service(new ScriptedLink(BookedAttempt), new ManualClock(Now), logger, consultants: consultants, issues: issues)
            .BookAsync(Attendee, Slot.StartsAt, placement: null, _afterAnswer.Add, new CancellationToken(canceled: failure == "caller left"));

        Assert.Equal(Consultant, answer.Consultant);
        Assert.Equal(Consultant.Id, SelfBookingWrite.From(Attendee.Email, answer, Now).Meeting!.ConsultantId);
        Assert.Equal((reported, reported), (logger.Entries.Count, issues.Captured.Count));
        Assert.All(issues.Captured, issue => Assert.Equal(
            new Dictionary<string, object?> { ["exceptionType"] = nameof(InvalidOperationException) }, issue.Context));
    }

    // Graph's resends carry it as the meeting's transactionId, so it must be the row's own id.
    [Fact]
    public async Task The_link_books_under_the_attempts_id()
    {
        var link = new ReservingLink();
        var log = new AlreadyBookedLog();

        await Service(link, new ManualClock(Now), new RecordingLogger<MeetingsService>(), log).BookAsync(Attendee, Slot.StartsAt, placement: null, _afterAnswer.Add, Cancellation);

        Assert.NotNull(log.StartedId);
        Assert.Equal(log.StartedId, link.AttemptId);
    }

    [Fact]
    public async Task A_booked_meeting_queues_one_invitation_under_the_attempts_id_with_its_consultant_event_and_email()
    {
        var sender = ScriptedServiceBusSender.Accepting();
        var log = new AlreadyBookedLog();

        await Service(new ScriptedLink(BookedAttempt), new ManualClock(Now), new RecordingLogger<MeetingsService>(), log, Invitations(sender))
            .BookAsync(Attendee, Slot.StartsAt, placement: null, _afterAnswer.Add, Cancellation);
        await SendAfterAnswerAsync();

        var message = Assert.Single(sender.Sent);
        var body = JsonNode.Parse(message.Body.ToString())!.AsObject();
        Assert.Equal(log.StartedId.ToString(), message.MessageId);
        Assert.Equal<(string?, string?, string?, string?)>(
            (message.MessageId, Consultant.Id.ToString(), BookedAttempt.Booking!.CalendarEventId, Attendee.Email),
            ((string?)body["bookingId"], (string?)body["consultantId"], (string?)body["calendarEventId"], (string?)body["email"]));
        Assert.Equal(4, body.Count);
    }

    // A customer can close the page mid-booking, but the meeting exists and they are invited.
    [Fact]
    public async Task A_booked_meeting_whose_caller_has_left_still_queues_its_invitation()
    {
        var sender = ScriptedServiceBusSender.Accepting();

        await Service(new ScriptedLink(BookedAttempt), new ManualClock(Now), new RecordingLogger<MeetingsService>(), invitations: Invitations(sender))
            .BookAsync(Attendee, Slot.StartsAt, placement: null, _afterAnswer.Add, new CancellationToken(canceled: true));
        await SendAfterAnswerAsync();

        Assert.Single(sender.Sent);
    }

    [Theory]
    [InlineData(MeetingBookingStatus.Rejected, false)]
    [InlineData(MeetingBookingStatus.Failed, false)]
    [InlineData(MeetingBookingStatus.Unknown, false)]
    [InlineData(MeetingBookingStatus.Blocked, false)]
    [InlineData(MeetingBookingStatus.Blocked, true)]
    [InlineData(MeetingBookingStatus.Booked, false)]
    public async Task An_attempt_with_no_calendar_event_queues_no_invitation(MeetingBookingStatus status, bool alreadyBooked)
    {
        var sender = ScriptedServiceBusSender.Accepting();
        var attempt = (status, alreadyBooked) switch
        {
            (_, true) => MeetingBookingAttempt.AlreadyBooked(Slot, Consultant),

            // A booking without an event, as the stub's, has nothing to invite the customer to.
            (MeetingBookingStatus.Booked, _) => MeetingBookingAttempt.Booked(new MeetingBooking(MeetingBookingOutcome.Booked, Slot, Consultant)),
            _ => MeetingBookingAttempt.NotBooked(status, new BadGatewayException("refused")),
        };

        await Record.ExceptionAsync(() => Service(new ScriptedLink(attempt), new ManualClock(Now), new RecordingLogger<MeetingsService>(), invitations: Invitations(sender))
            .BookAsync(Attendee, Slot.StartsAt, placement: null, _afterAnswer.Add, Cancellation));
        await SendAfterAnswerAsync();

        Assert.Empty(sender.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_queue_that_never_answers_even_its_cancellation_or_refuses_leaves_the_meeting_booked_and_reports_its_booking(bool hangs)
    {
        var clock = new ManualClock(Now);
        var issues = new RecordingIssueReporter();
        var logger = new RecordingLogger<ServiceBusMeetingInvitations>();
        var log = new AlreadyBookedLog();
        // The SDK ignores the token while it opens its connection, so a hanging send ignores it too.
        var sender = hangs
            ? new ScriptedServiceBusSender(_ => new TaskCompletionSource().Task)
            : ScriptedServiceBusSender.Failing(new ServiceBusException($"Send for {Attendee.Email} refused", ServiceBusFailureReason.ServiceBusy));

        var answer = await Service(new ScriptedLink(BookedAttempt), clock, new RecordingLogger<MeetingsService>(), log, new ServiceBusMeetingInvitations(sender, issues, clock, logger))
            .BookAsync(Attendee, Slot.StartsAt, placement: null, _afterAnswer.Add, Cancellation);
        var sending = SendAfterAnswerAsync();
        clock.Advance(Timeouts.MeetingInvitationSend);
        await sending.WaitAsync(Guard, Cancellation);

        Assert.Equal(MeetingBookingOutcome.Booked, answer.Outcome);
        var issue = Assert.Single(issues.Captured);
        Assert.Equal(ServiceBusMeetingInvitations.NotQueuedIssue, issue.Message);
        Assert.Equal(log.StartedId, issue.Context!["bookingId"]);
        Assert.DoesNotContain(Attendee.Email, Assert.Single(logger.Entries).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_booked_meeting_answers_before_its_invitation_and_self_booking_which_are_sent_side_by_side(bool invitationFirst)
    {
        var clock = new ManualClock(Now);
        var issues = new RecordingIssueReporter();
        var log = new AlreadyBookedLog();
        var invitationSend = new TaskCompletionSource();
        var selfBookingSend = new TaskCompletionSource();
        var invitationSender = new ScriptedServiceBusSender(_ => invitationSend.Task);
        var selfBookingSender = new ScriptedServiceBusSender(_ => selfBookingSend.Task);
        var invitations = new ServiceBusMeetingInvitations(invitationSender, issues, clock, new RecordingLogger<ServiceBusMeetingInvitations>());
        var upload = new ServiceBusHubSpotUpload(selfBookingSender, issues, clock, new RecordingLogger<ServiceBusHubSpotUpload>());

        var answer = await Service(new ScriptedLink(BookedAttempt), clock, new RecordingLogger<MeetingsService>(), log, invitations, upload: upload)
            .BookAsync(Attendee, Slot.StartsAt, placement: null, _afterAnswer.Add, Cancellation).WaitAsync(Guard, Cancellation);
        Assert.Equal((0, 0), (invitationSender.Sent.Count, selfBookingSender.Sent.Count));

        var sending = SendAfterAnswerAsync();
        Assert.Equal((1, 1, false), (invitationSender.Sent.Count, selfBookingSender.Sent.Count, sending.IsCompleted));
        var (first, second) = invitationFirst ? (invitationSend, selfBookingSend) : (selfBookingSend, invitationSend);
        first.SetException(new ServiceBusException("refused", ServiceBusFailureReason.ServiceBusy));
        Assert.False(sending.IsCompleted);
        second.SetResult();
        await sending.WaitAsync(Guard, Cancellation);

        Assert.Equal(MeetingBookingOutcome.Booked, answer.Outcome);
        Assert.Equal(log.StartedId, Assert.Single(issues.Captured).Context!["bookingId"]);
    }

    // Dennis has no dates, so the reservation gets Louise alone while hers include 10 November, or no one.
    [Theory]
    [InlineData(0, null, true)]
    [InlineData(1, null, false)]
    [InlineData(-7, 0, false)]
    [InlineData(-7, 1, true)]
    public async Task A_consultant_is_handed_to_the_reservation_from_their_start_and_before_their_end(int startDays, int? endDays, bool handed)
    {
        var day = new DateOnly(2026, 11, 10);
        var louise = (await Stub.GetConsultantsAsync(Cancellation))[1];
        var log = new ReservingLog();
        var consultants = new ScriptedFinoboConsultantRepository
        {
            BookableDates = { new(louise.Id, day.AddDays(startDays), endDays is { } end ? day.AddDays(end) : null) },
        };

        var refusal = await Record.ExceptionAsync(() => StubService(log, consultants).BookAsync(Attendee, JustAfterMidnight, placement: null, _afterAnswer.Add, Cancellation));

        MeetingConsultant[] expected = handed ? [louise] : [];
        Assert.Equal(expected, log.Candidates);
        Assert.Equal(handed ? null : MeetingMessages.NoFreeConsultant, refusal?.Message);
    }

    // The rows come back Louise first, so only the link's own order hands Dennis first.
    [Fact]
    public async Task The_candidates_within_their_dates_keep_the_links_order()
    {
        var stubConsultants = await Stub.GetConsultantsAsync(Cancellation);
        var log = new ReservingLog();

        await StubService(log, ScriptedFinoboConsultantRepository.Bookable(stubConsultants[1].Id, stubConsultants[0].Id))
            .BookAsync(Attendee, JustAfterMidnight, placement: null, _afterAnswer.Add, Cancellation);

        Assert.Equal(stubConsultants, log.Candidates);
    }

    [Fact]
    public async Task The_dates_are_read_on_every_booking_so_a_consultant_given_dates_is_handed_at_the_next()
    {
        var louise = (await Stub.GetConsultantsAsync(Cancellation))[1];
        var log = new ReservingLog();
        var consultants = new ScriptedFinoboConsultantRepository();
        var service = StubService(log, consultants);

        await Assert.ThrowsAsync<ConflictException>(() => service.BookAsync(Attendee, JustAfterMidnight, placement: null, _afterAnswer.Add, Cancellation));
        consultants.BookableDates.Add(new(louise.Id, DateOnly.MinValue, InactiveFrom: null));
        await service.BookAsync(Attendee, JustAfterMidnight, placement: null, _afterAnswer.Add, Cancellation);

        Assert.Equal([louise], log.Candidates);
    }

    /// <summary>Runs the sends the bookings handed over, one after another, as Kestrel runs a response's completion callbacks.</summary>
    private async Task SendAfterAnswerAsync()
    {
        foreach (var sends in _afterAnswer)
        {
            await sends();
        }
    }

    /// <summary>An attempt log that answers every booking as the person's meeting at that start, or one that reserves it.</summary>
    private static IMeetingBookingRepository AttemptLog(bool alreadyBooked) => alreadyBooked ? new AlreadyBookedLog() : new ReservingLog();

    /// <summary>The service over the stub link, reserving with <paramref name="log"/> among <paramref name="consultants"/>' dates.</summary>
    private static MeetingsService StubService(ReservingLog log, ScriptedFinoboConsultantRepository consultants) =>
        Service(Stub, new ManualClock(Now), new RecordingLogger<MeetingsService>(), log, consultants: consultants);

    private static MeetingsService Service(
        IMeetingScheduler link,
        TimeProvider clock,
        ILogger<MeetingsService> logger,
        IMeetingBookingRepository? log = null,
        IMeetingInvitations? invitations = null,
        IFinoboConsultantRepository? consultants = null,
        RecordingIssueReporter? issues = null,
        IHubSpotUpload? upload = null) =>
        new(
            link,
            log ?? new AlreadyBookedLog(),
            new NoClosedDays(),
            consultants ?? ScriptedFinoboConsultantRepository.Bookable(Consultant.Id),
            invitations ?? new NullMeetingInvitations(new RecordingLogger<NullMeetingInvitations>()),
            upload ?? new NullHubSpotUpload(),
            new MeetingEmailKey("unit-meetings-key"),
            issues ?? new RecordingIssueReporter(),
            new RequestAnalyticsService(new RecordingAnalyticsClient(), distinctId: null, sessionId: null),
            clock,
            logger);

    private static ServiceBusMeetingInvitations Invitations(ScriptedServiceBusSender sender) =>
        new(sender, new RecordingIssueReporter(), TimeProvider.System, new RecordingLogger<ServiceBusMeetingInvitations>());

    /// <summary>A link that answers every booking with one scripted attempt, without a reservation.</summary>
    private sealed class ScriptedLink(MeetingBookingAttempt attempt) : IMeetingScheduler
    {
        public Task<MeetingFreeTimes> GetFreeTimesAsync(DateOnly month, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<MeetingConsultant>> GetConsultantsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string?> GetPhotoAsync(Guid consultantId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DateTimeOffset?> FindMeetingStartAsync(Guid consultantId, string calendarEventId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MeetingBookingAttempt> BookAsync(
            Guid attemptId,
            MeetingAttendee attendee,
            DateTimeOffset startsAt,
            Func<MeetingSlot, IReadOnlyList<MeetingConsultant>, DateTimeOffset, Task<MeetingReservationAnswer>> reserve,
            CancellationToken cancellationToken) =>
            Task.FromResult(attempt);
    }

    /// <summary>An attempt log whose every reservation meets the person's booked meeting at the same start.</summary>
    private sealed class AlreadyBookedLog : IMeetingBookingRepository
    {
        /// <summary>The id of the attempt it was asked to start.</summary>
        internal Guid? StartedId { get; private set; }

        public Task StartAsync(PendingMeetingBooking pendingAttempt, CancellationToken cancellationToken)
        {
            StartedId = pendingAttempt.Id;

            return Task.CompletedTask;
        }

        public Task<MeetingConsultantChoice> ReserveAsync(
            PendingMeetingBooking pendingAttempt,
            MeetingSlot requestedSlot,
            IReadOnlyList<MeetingConsultant> candidates,
            DateTimeOffset readStartedAt,
            DateTimeOffset expiresAt,
            CancellationToken cancellationToken) =>
            Task.FromResult(MeetingConsultantChoice.BlockedBy(new OpenMeetingBooking(MeetingBookingStatus.Booked, requestedSlot, Consultant.Id)));

        public Task<IReadOnlyList<MeetingConsultantHold>> ListHoldsAsync(
            DateTimeOffset startsAt,
            DateTimeOffset endsAt,
            DateTimeOffset readStartedAt,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<BookedMeeting>> ListBookedOverlapsAsync(string emailKey, MeetingSlot requestedSlot, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<BookedMeeting>>([]);

        public Task CancelAsync(Guid attemptId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SettleAsync(Guid attemptId, MeetingBookingAttempt attempt, DateTimeOffset expiresAt, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    /// <summary>An attempt log that reserves every booking with its first candidate, or none where it is handed none.</summary>
    private sealed class ReservingLog : IMeetingBookingRepository
    {
        /// <summary>The candidates the last reservation was handed.</summary>
        internal IReadOnlyList<MeetingConsultant>? Candidates { get; private set; }

        public Task StartAsync(PendingMeetingBooking pendingAttempt, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<MeetingConsultantChoice> ReserveAsync(
            PendingMeetingBooking pendingAttempt,
            MeetingSlot requestedSlot,
            IReadOnlyList<MeetingConsultant> candidates,
            DateTimeOffset readStartedAt,
            DateTimeOffset expiresAt,
            CancellationToken cancellationToken)
        {
            Candidates = candidates;

            return Task.FromResult(candidates.Count > 0 ? MeetingConsultantChoice.Chosen(candidates[0]) : MeetingConsultantChoice.NoneFree);
        }

        public Task<IReadOnlyList<MeetingConsultantHold>> ListHoldsAsync(
            DateTimeOffset startsAt,
            DateTimeOffset endsAt,
            DateTimeOffset readStartedAt,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<BookedMeeting>> ListBookedOverlapsAsync(string emailKey, MeetingSlot requestedSlot, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<BookedMeeting>>([]);

        public Task CancelAsync(Guid attemptId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SettleAsync(Guid attemptId, MeetingBookingAttempt attempt, DateTimeOffset expiresAt, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    /// <summary>A link that books every meeting the reservation gives <see cref="Consultant"/>, and fails if asked for its consultants or a photo.</summary>
    private sealed class ReservingLink : IMeetingScheduler
    {
        /// <summary>The attempt id the booking was asked under.</summary>
        internal Guid? AttemptId { get; private set; }

        public Task<MeetingFreeTimes> GetFreeTimesAsync(DateOnly month, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<MeetingConsultant>> GetConsultantsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string?> GetPhotoAsync(Guid consultantId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DateTimeOffset?> FindMeetingStartAsync(Guid consultantId, string calendarEventId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async Task<MeetingBookingAttempt> BookAsync(
            Guid attemptId,
            MeetingAttendee attendee,
            DateTimeOffset startsAt,
            Func<MeetingSlot, IReadOnlyList<MeetingConsultant>, DateTimeOffset, Task<MeetingReservationAnswer>> reserve,
            CancellationToken cancellationToken)
        {
            AttemptId = attemptId;
            var slot = new MeetingSlot(startsAt, startsAt + MeetingHours.Length);
            var answer = await reserve(slot, [Consultant], DateTimeOffset.MinValue);

            return answer.Refusal ?? MeetingBookingAttempt.Booked(new MeetingBooking(MeetingBookingOutcome.Booked, slot, answer.Consultant));
        }
    }

    /// <summary>A closed-day table with no day in it.</summary>
    private sealed class NoClosedDays : IMeetingClosedDayRepository
    {
        public Task<IReadOnlySet<DateOnly>> ListClosedDaysAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DateOnly>>(new HashSet<DateOnly>());
    }
}
