using System.Text.Json;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

using StoredAttempt = FinoboPlatform.Infrastructure.Persistence.Entities.MeetingBooking;

namespace FinoboPlatform.IntegrationTests.Modules.Meetings;

/// <summary>
/// The booking attempt log in <c>platform.meeting_booking</c> and the guard over it, through the service that writes it, and the
/// consultants' holds the free times read from it.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class MeetingsServiceTests(PlatformDatabaseFixture database)
{
    private const string CheckViolation = "23514";

    private const string CalendarEventId = "AAMkAGI1AAAt9AHjAAA=";

    private const string DistinctId = "0192f3c4-posthog-distinct-id";

    private static readonly MeetingEmailKey EmailKey = new("integration-suite-meetings-key");

    private static readonly DateTimeOffset StartsAt = new(2026, 11, 3, 10, 0, 0, TimeSpan.FromHours(1));

    /// <summary>The link's one meeting length.</summary>
    private static readonly TimeSpan HalfHour = TimeSpan.FromMinutes(30);

    private static readonly MeetingBookingAttempt Booked = MeetingBookingAttempt.Booked(new MeetingBooking(
        MeetingBookingOutcome.Booked,
        new MeetingSlot(StartsAt, StartsAt + HalfHour),
        new MeetingConsultant(Guid.NewGuid(), "Dennis"),
        CalendarEventId));

    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(5);

    /// <summary>A week ahead on the hour, so Postgres keeps every tick of it.</summary>
    private static readonly DateTimeOffset WeekAheadStart = new(DateTime.UtcNow.Date.AddDays(7).AddHours(9), TimeSpan.Zero);

    private static readonly MeetingConsultant Consultant = new(Guid.NewGuid(), "Dennis");

    /// <summary>Bounds a wait that should have ended, so a hang fails instead of stalling the suite.</summary>
    private static readonly TimeSpan HangTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeZoneInfo Copenhagen = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    private readonly RecordingIssues _issues = new();

    private readonly RecordingAnalytics _analytics = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(MeetingBookingStatus.Booked, "booked")]
    [InlineData(MeetingBookingStatus.Rejected, "rejected")]
    [InlineData(MeetingBookingStatus.Failed, "failed")]
    [InlineData(MeetingBookingStatus.Unknown, "unknown")]
    public async Task Every_attempt_leaves_one_settled_row_with_its_outcome_and_no_email(MeetingBookingStatus status, string storedStatus)
    {
        var email = NewEmail();
        var attempt = status == MeetingBookingStatus.Booked
            ? Booked
            : MeetingBookingAttempt.NotBooked(status, new BadGatewayException("refused"), 400);

        var thrown = await Record.ExceptionAsync(() => BookAsync(new Link(attempt), email));
        var row = Assert.Single(await RowsOfAsync(email));

        Assert.Same(attempt.Failure, thrown);
        Assert.Equal((storedStatus, (short?)attempt.HttpStatus, attempt.Booking?.CalendarEventId), (row.Status, row.HttpStatus, row.CalendarEventId));
        Assert.Null(row.LeaseExpiresAt);
        Assert.NotNull(row.ResolvedAt);
        Assert.DoesNotContain(email.Split('@')[0], JsonSerializer.Serialize(row), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_attempt_is_pending_under_a_lease_with_its_reserved_end_while_the_link_is_asked()
    {
        var email = NewEmail();
        StoredAttempt? pendingAttempt = null;

        await BookAsync(new Link(Booked, async () => pendingAttempt = Assert.Single(await RowsOfAsync(email))), email);

        Assert.NotNull(pendingAttempt);
        Assert.Equal(("pending", StartsAt.UtcDateTime, (StartsAt + HalfHour).UtcDateTime), (pendingAttempt.Status, pendingAttempt.StartsAt, pendingAttempt.EndsAt));
        Assert.Equal(pendingAttempt.CreatedAt + MeetingsService.Lease, pendingAttempt.LeaseExpiresAt!.Value, ClockSkew);
        Assert.Equal(pendingAttempt.CreatedAt + MeetingsService.Retention, pendingAttempt.ExpiresAt, ClockSkew);
    }

    [Theory]
    [InlineData(MeetingBookingStatus.Booked, true)]
    [InlineData(MeetingBookingStatus.Unknown, true)]
    [InlineData(MeetingBookingStatus.Rejected, false)]
    [InlineData(MeetingBookingStatus.Failed, false)]
    public async Task A_meeting_further_out_than_the_retention_is_kept_through_its_day_only_if_it_may_exist(
        MeetingBookingStatus status,
        bool keptThroughItsDay)
    {
        var email = NewEmail();
        var (startsAt, dayEnd) = FarOutMeeting();
        var farOut = status == MeetingBookingStatus.Booked
            ? MeetingBookingAttempt.Booked(new MeetingBooking(
                MeetingBookingOutcome.Booked, new MeetingSlot(startsAt, startsAt.AddMinutes(30)), Consultant: null))
            : MeetingBookingAttempt.NotBooked(status, new NotConfirmedException());

        var thrown = await Record.ExceptionAsync(() => BookAsync(new Link(farOut), email, startsAt: startsAt));
        var row = Assert.Single(await RowsOfAsync(email));

        Assert.Same(farOut.Failure, thrown);
        Assert.Equal(keptThroughItsDay ? dayEnd : row.CreatedAt + MeetingsService.Retention, row.ExpiresAt, ClockSkew);
    }

    [Fact]
    public async Task A_reserved_attempt_is_kept_through_its_meetings_day_even_if_it_is_never_settled()
    {
        var email = NewEmail();
        var (startsAt, dayEnd) = FarOutMeeting();
        StoredAttempt? reservedAttempt = null;

        var link = new Link(BookedAhead(new MeetingSlot(startsAt, startsAt + HalfHour)), async () => reservedAttempt = Assert.Single(await RowsOfAsync(email)));

        await BookAsync(link, email, startsAt: startsAt);

        Assert.NotNull(reservedAttempt);
        Assert.Equal(dayEnd, reservedAttempt.ExpiresAt);
    }

    [Fact]
    public async Task A_refused_attempt_is_kept_only_the_retention_however_far_out_its_meeting_is()
    {
        var email = NewEmail();
        var (startsAt, _) = FarOutMeeting();
        var unconfirmedAttempt = MeetingBookingAttempt.NotBooked(MeetingBookingStatus.Unknown, new NotConfirmedException());
        await Record.ExceptionAsync(() => BookAsync(new Link(unconfirmedAttempt), email, startsAt: startsAt));

        var overlappingStart = startsAt.AddMinutes(15);
        var overlappingLink = new Link(BookedAhead(new MeetingSlot(overlappingStart, overlappingStart + HalfHour)));

        await Assert.ThrowsAsync<ConflictException>(() => BookAsync(overlappingLink, email, startsAt: overlappingStart));

        var blockedAttempt = Assert.Single(await RowsOfAsync(email), row => row.Status == "blocked");
        Assert.Equal(blockedAttempt.CreatedAt + MeetingsService.Retention, blockedAttempt.ExpiresAt, ClockSkew);
    }

    [Fact]
    public async Task An_attempt_is_settled_after_its_caller_has_left()
    {
        var email = NewEmail();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);

        await BookAsync(new Link(Booked, caller.CancelAsync), email, caller.Token);

        Assert.Equal("booked", Assert.Single(await RowsOfAsync(email)).Status);
    }

    [Fact]
    public async Task An_attempt_whose_caller_left_before_the_booking_was_sent_is_settled_failed_and_captures_nothing()
    {
        var email = NewEmail();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        var leaving = new Link(Booked, async () =>
        {
            await caller.CancelAsync();
            caller.Token.ThrowIfCancellationRequested();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => BookAsync(leaving, email, caller.Token, distinctId: DistinctId));

        Assert.Equal("failed", Assert.Single(await RowsOfAsync(email)).Status);
        Assert.Empty(_analytics.Events);
    }

    [Fact]
    public async Task A_scheduler_that_throws_leaves_the_attempt_failed_and_the_person_free_to_book()
    {
        var email = NewEmail();
        var throwingLink = new Link(BookedAhead(), () => throw new ArgumentOutOfRangeException(nameof(email)));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => BookAsync(throwingLink, email, startsAt: WeekAheadStart));
        var booking = await BookAsync(new Link(BookedAhead()), email, startsAt: WeekAheadStart);

        Assert.Equal(MeetingBookingOutcome.Booked, booking.Outcome);
        Assert.Equal(["booked", "failed"], await StatusesOfAsync(email));
    }

    [Fact]
    public async Task One_attempt_per_person_is_in_flight_so_two_concurrent_requests_book_one_meeting()
    {
        var email = NewEmail();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var link = new Link(BookedAhead(), () => release.Task);
        Task<Exception?>[] requests =
        [
            Record.ExceptionAsync(() => BookAsync(link, email, startsAt: WeekAheadStart)).AsTask(),
            Record.ExceptionAsync(() => BookAsync(link, email, startsAt: WeekAheadStart)).AsTask(),
        ];

        // The link holds the booked request, so the refused one answers first; let both through and neither does.
        try
        {
            Assert.IsType<InProgressException>(await await Task.WhenAny(requests).WaitAsync(HangTimeout, Cancellation));
        }
        finally
        {
            release.TrySetResult();
        }

        Assert.Single(await Task.WhenAll(requests), answer => answer is null);
        Assert.Equal(1, link.BookingCount);
        Assert.Equal(["blocked", "booked"], await StatusesOfAsync(email));
    }

    [Fact]
    public async Task A_request_while_the_persons_attempt_runs_is_in_progress_even_at_a_time_it_does_not_overlap()
    {
        var email = NewEmail();
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var heldLink = new Link(BookedAhead(), async () =>
        {
            asked.TrySetResult();
            await release.Task;
        });
        var laterStart = WeekAheadStart.AddHours(3);
        var laterLink = new Link(BookedAhead(new MeetingSlot(laterStart, laterStart + HalfHour)));
        var heldRequest = BookAsync(heldLink, email, startsAt: WeekAheadStart);

        // Held once reserved, so the later request meets a running attempt and no overlap.
        try
        {
            await asked.Task.WaitAsync(HangTimeout, Cancellation);
            await Assert.ThrowsAsync<InProgressException>(() => BookAsync(laterLink, email, startsAt: laterStart));
        }
        finally
        {
            release.TrySetResult();
        }

        await heldRequest;
        Assert.Equal(0, laterLink.BookingCount);
        Assert.Equal(["blocked", "booked"], await StatusesOfAsync(email));
    }

    [Fact]
    public async Task The_booked_time_again_is_answered_already_booked_as_it_was_booked_with_its_consultant_without_a_booking()
    {
        var email = NewEmail();
        var consultants = NewConsultants();
        // Booked 45 minutes long and retried on 30, so the end can only be the stored one.
        var heldSlot = new MeetingSlot(WeekAheadStart, WeekAheadStart.AddMinutes(45));
        await BookAsync(new Link(BookedAhead(heldSlot), consultants: consultants), email, startsAt: WeekAheadStart);
        var secondLink = new Link(BookedAhead(), consultants: consultants);

        var answer = await BookAsync(secondLink, email, startsAt: WeekAheadStart);

        Assert.Equal(new MeetingBooking(MeetingBookingOutcome.AlreadyBooked, heldSlot, EveryConsultantBookable.Row(consultants[0].Id)), answer);
        Assert.Equal(Copenhagen.GetUtcOffset(WeekAheadStart), answer.Slot.StartsAt.Offset);
        Assert.Equal(0, secondLink.BookingCount);
        Assert.Equal(["blocked", "booked"], await StatusesOfAsync(email));
    }

    [Fact]
    public async Task A_retry_at_either_start_of_two_overlapping_booked_meetings_is_the_one_at_that_start_already_booked()
    {
        var email = NewEmail();
        // Seeded directly, since no booking through the guard leaves two booked meetings overlapping.
        var earlierSlot = new MeetingSlot(WeekAheadStart, WeekAheadStart + HalfHour);
        var laterSlot = new MeetingSlot(WeekAheadStart.AddMinutes(15), WeekAheadStart.AddMinutes(45));
        await SeedAsync(email, "booked", earlierSlot.StartsAt, endsAt: earlierSlot.EndsAt);
        await SeedAsync(email, "booked", laterSlot.StartsAt, endsAt: laterSlot.EndsAt);

        // Each retry overlaps both and needs the other one first, so no order Postgres reads them in answers both.
        var earlierRetry = await BookAsync(new Link(BookedAhead(earlierSlot)), email, startsAt: earlierSlot.StartsAt);
        var laterRetry = await BookAsync(new Link(BookedAhead(laterSlot)), email, startsAt: laterSlot.StartsAt);

        Assert.Equal(
            ((MeetingBookingOutcome.AlreadyBooked, earlierSlot), (MeetingBookingOutcome.AlreadyBooked, laterSlot)),
            ((earlierRetry.Outcome, earlierRetry.Slot), (laterRetry.Outcome, laterRetry.Slot)));
    }

    [Theory]
    [InlineData(MeetingBookingStatus.Booked, "booked")]
    [InlineData(MeetingBookingStatus.Unknown, "unknown")]
    public async Task A_time_overlapping_the_persons_meeting_is_refused_as_a_conflict_and_logged_blocked(
        MeetingBookingStatus status,
        string storedStatus)
    {
        var email = NewEmail();
        var firstAttempt = status == MeetingBookingStatus.Booked ? BookedAhead() : MeetingBookingAttempt.NotBooked(status, new NotConfirmedException());
        await Record.ExceptionAsync(() => BookAsync(new Link(firstAttempt), email, startsAt: WeekAheadStart));
        var overlappingStart = WeekAheadStart.AddMinutes(15);
        var secondLink = new Link(BookedAhead(new MeetingSlot(overlappingStart, overlappingStart + HalfHour)));

        var thrown = await Record.ExceptionAsync(() => BookAsync(secondLink, email, startsAt: overlappingStart));

        Assert.IsType<ConflictException>(thrown);
        Assert.Equal(0, secondLink.BookingCount);
        Assert.Equal(["blocked", storedStatus], await StatusesOfAsync(email));
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("blocked")]
    public async Task A_time_overlapping_an_attempt_that_booked_nothing_books(string storedStatus)
    {
        var email = NewEmail();
        // A reserved attempt keeps its end after the scheduler refuses it or the guard blocks it.
        await SeedAsync(email, storedStatus, WeekAheadStart, endsAt: WeekAheadStart + HalfHour);
        var overlappingStart = WeekAheadStart.AddMinutes(15);
        var overlappingSlot = new MeetingSlot(overlappingStart, overlappingStart + HalfHour);

        var booking = await BookAsync(new Link(BookedAhead(overlappingSlot)), email, startsAt: overlappingStart);

        Assert.Equal((MeetingBookingOutcome.Booked, overlappingSlot), (booking.Outcome, booking.Slot));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(-30)]
    public async Task A_time_right_after_or_before_the_booked_meeting_books_a_second_meeting(int minutesApart)
    {
        var email = NewEmail();
        var otherStart = WeekAheadStart.AddMinutes(minutesApart);
        await BookAsync(new Link(BookedAhead()), email, startsAt: WeekAheadStart);

        var secondBooking = await BookAsync(new Link(BookedAhead(new MeetingSlot(otherStart, otherStart + HalfHour))), email, startsAt: otherStart);

        Assert.Equal(MeetingBookingOutcome.Booked, secondBooking.Outcome);
        Assert.Equal(["booked", "booked"], await StatusesOfAsync(email));
    }

    [Fact]
    public async Task Another_person_books_the_same_time()
    {
        await BookAsync(new Link(BookedAhead()), NewEmail(), startsAt: WeekAheadStart);

        var otherBooking = await BookAsync(new Link(BookedAhead()), NewEmail(), startsAt: WeekAheadStart);

        Assert.Equal(MeetingBookingOutcome.Booked, otherBooking.Outcome);
    }

    [Theory]
    [InlineData(MeetingBookingStatus.Booked, 1)]
    [InlineData(MeetingBookingStatus.Unknown, 1)]
    [InlineData(MeetingBookingStatus.Rejected, 0)]
    [InlineData(MeetingBookingStatus.Failed, 0)]
    public async Task Another_person_at_an_overlapping_time_gets_the_next_consultant_only_while_the_first_ones_meeting_exists_or_may(
        MeetingBookingStatus status,
        int secondConsultant)
    {
        var (firstEmail, secondEmail) = (NewEmail(), NewEmail());
        var consultants = NewConsultants();
        var firstAttempt = status == MeetingBookingStatus.Booked ? BookedAhead() : MeetingBookingAttempt.NotBooked(status, new NotConfirmedException());
        await Record.ExceptionAsync(() => BookAsync(new Link(firstAttempt, consultants: consultants), firstEmail, startsAt: WeekAheadStart));

        var overlappingStart = WeekAheadStart.AddMinutes(15);
        var overlappingLink = new Link(BookedAhead(new MeetingSlot(overlappingStart, overlappingStart + HalfHour)), consultants: consultants);

        await BookAsync(overlappingLink, secondEmail, startsAt: overlappingStart);

        Assert.Equal(
            [consultants[0].Id, consultants[secondConsultant].Id],
            [Assert.Single(await RowsOfAsync(firstEmail)).ConsultantId, Assert.Single(await RowsOfAsync(secondEmail)).ConsultantId]);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(-30)]
    public async Task Another_persons_meeting_right_after_or_before_one_gets_the_same_consultant(int minutesApart)
    {
        var (firstEmail, secondEmail) = (NewEmail(), NewEmail());
        var consultants = NewConsultants();
        var otherStart = WeekAheadStart.AddMinutes(minutesApart);
        await BookAsync(new Link(BookedAhead(), consultants: consultants), firstEmail, startsAt: WeekAheadStart);

        await BookAsync(new Link(BookedAhead(new MeetingSlot(otherStart, otherStart + HalfHour)), consultants: consultants), secondEmail, startsAt: otherStart);

        Assert.Equal(
            [consultants[0].Id, consultants[0].Id],
            [Assert.Single(await RowsOfAsync(firstEmail)).ConsultantId, Assert.Single(await RowsOfAsync(secondEmail)).ConsultantId]);
    }

    [Fact]
    public async Task A_time_every_consultant_is_taken_at_is_refused_as_a_conflict_and_logged_blocked_without_one()
    {
        var consultants = NewConsultants();
        await BookAsync(new Link(BookedAhead(), consultants: consultants), NewEmail(), startsAt: WeekAheadStart);
        await BookAsync(new Link(BookedAhead(), consultants: consultants), NewEmail(), startsAt: WeekAheadStart);
        var email = NewEmail();
        var link = new Link(BookedAhead(), consultants: consultants);

        var refusal = await Assert.ThrowsAsync<ConflictException>(() => BookAsync(link, email, startsAt: WeekAheadStart));

        var row = Assert.Single(await RowsOfAsync(email));
        Assert.Equal((MeetingMessages.NoFreeConsultant, "blocked", (Guid?)null), (refusal.Message, row.Status, row.ConsultantId));
        Assert.Equal(0, link.BookingCount);
    }

    [Fact]
    public async Task A_time_no_consultant_is_free_at_is_refused_as_a_conflict_and_logged_blocked_without_one()
    {
        var email = NewEmail();
        var link = new Link(BookedAhead(), consultants: []);

        var refusal = await Assert.ThrowsAsync<ConflictException>(() => BookAsync(link, email, startsAt: WeekAheadStart, distinctId: DistinctId));

        Assert.Equal((MeetingMessages.NoFreeConsultant, "blocked"), (refusal.Message, Assert.Single(await RowsOfAsync(email)).Status));
        Assert.Equal(0, link.BookingCount);
        Assert.Equal(new Dictionary<string, object> { ["placement"] = "result_yes", ["reason"] = "blocked" }, Assert.Single(_analytics.Events).Properties);
    }

    [Fact]
    public async Task Concurrent_bookings_of_one_time_each_get_a_consultant_of_their_own_until_none_is_left()
    {
        var consultants = NewConsultants();
        string[] emails = [NewEmail(), NewEmail(), NewEmail(), NewEmail()];
        var waiting = 0;
        var allReserving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Every request starts its attempt first, so all of them reserve at once.
        Task BeforeReserve()
        {
            if (Interlocked.Increment(ref waiting) == emails.Length)
            {
                allReserving.TrySetResult();
            }

            return allReserving.Task.WaitAsync(HangTimeout, Cancellation);
        }

        var answers = await Task.WhenAll(emails.Select(email => Record.ExceptionAsync(() =>
            BookAsync(new Link(BookedAhead(), beforeReserve: BeforeReserve, consultants: consultants), email, startsAt: WeekAheadStart)).AsTask()));
        var consultantIds = (await Task.WhenAll(emails.Select(RowsOfAsync))).Select(rows => Assert.Single(rows).ConsultantId);

        Assert.Equal(2, answers.Count(answer => answer is null));
        Assert.All(answers.OfType<Exception>(), answer => Assert.Equal(MeetingMessages.NoFreeConsultant, Assert.IsType<ConflictException>(answer).Message));
        Assert.Equal(consultants.Select(consultant => consultant.Id).Order(), consultantIds.OfType<Guid>().Order());
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, typeof(ConflictException))]
    public async Task A_pending_attempt_past_its_lease_counts_as_unknown_and_refuses_only_a_time_it_reserved(bool reserved, Type? refusalType)
    {
        var email = NewEmail();
        await SeedAsync(email, "pending", WeekAheadStart, endsAt: reserved ? WeekAheadStart + HalfHour : null);

        var thrown = await Record.ExceptionAsync(() => BookAsync(new Link(BookedAhead()), email, startsAt: WeekAheadStart));

        Assert.Equal(refusalType, thrown?.GetType());
        Assert.Single(await RowsOfAsync(email), row => row.Status == "unknown");
    }

    [Fact]
    public async Task A_booking_leaves_another_persons_attempt_past_its_lease_pending()
    {
        var otherEmail = NewEmail();
        await SeedAsync(otherEmail, "pending", WeekAheadStart);

        await BookAsync(new Link(BookedAhead()), NewEmail(), startsAt: WeekAheadStart);

        Assert.Equal("pending", Assert.Single(await RowsOfAsync(otherEmail)).Status);
    }

    [Fact]
    public async Task An_attempt_whose_lease_another_took_over_sends_nothing_and_is_logged_blocked()
    {
        var email = NewEmail();
        var tomorrow = WeekAheadStart.AddDays(1);
        var stalledLink = new Link(BookedAhead(), beforeReserve: async () =>
        {
            await RunOutLeaseAsync(email);
            await BookAsync(new Link(BookedAhead(new MeetingSlot(tomorrow, tomorrow + HalfHour))), email, startsAt: tomorrow);
        });

        await Assert.ThrowsAsync<ConflictException>(() => BookAsync(stalledLink, email, startsAt: WeekAheadStart));

        Assert.Equal(0, stalledLink.BookingCount);
        Assert.Equal(["blocked", "booked"], await StatusesOfAsync(email));
    }

    [Fact]
    public async Task A_booked_attempt_without_an_end_is_refused_by_the_status_check()
    {
        var refusal = await Assert.ThrowsAsync<DbUpdateException>(() => SeedAsync(NewEmail(), "booked", WeekAheadStart));

        Assert.Equal(CheckViolation, Assert.IsType<PostgresException>(refusal.InnerException).SqlState);
    }

    [Fact]
    public async Task A_booking_deletes_every_expired_attempt_and_keeps_the_rest()
    {
        var expiredEmail = NewEmail();
        var keptEmail = NewEmail();
        await SeedAsync(expiredEmail, "rejected", WeekAheadStart, expiresAt: DateTime.UtcNow.AddMinutes(-1));
        await SeedAsync(keptEmail, "rejected", WeekAheadStart, expiresAt: DateTime.UtcNow.AddMinutes(1));

        await BookAsync(new Link(BookedAhead()), NewEmail(), startsAt: WeekAheadStart);

        Assert.Empty(await RowsOfAsync(expiredEmail));
        Assert.Single(await RowsOfAsync(keptEmail));
    }

    [Fact]
    public async Task The_holds_are_the_booked_unknown_and_pending_attempts_overlapping_the_time_with_their_consultant()
    {
        var readStartedAt = DateTimeOffset.UtcNow;
        var slot = new MeetingSlot(WeekAheadStart, WeekAheadStart + HalfHour);
        var consultants = new Dictionary<string, Guid>();
        foreach (var status in new[] { "booked", "unknown", "pending", "rejected", "failed", "blocked", "cancelled" })
        {
            consultants[status] = Guid.NewGuid();
            await SeedAsync(NewEmail(), status, slot.StartsAt, endsAt: slot.EndsAt, consultantId: consultants[status]);
        }

        // Half-open, so a meeting ending as the time starts, or starting as it ends, holds nothing during it.
        var previousConsultant = Guid.NewGuid();
        var nextConsultant = Guid.NewGuid();
        await SeedAsync(NewEmail(), "booked", slot.StartsAt - HalfHour, endsAt: slot.StartsAt, consultantId: previousConsultant);
        await SeedAsync(NewEmail(), "booked", slot.EndsAt, endsAt: slot.EndsAt + HalfHour, consultantId: nextConsultant);

        // A row with no consultant holds no one, though it overlaps.
        await SeedAsync(NewEmail(), "booked", slot.StartsAt, endsAt: slot.EndsAt);

        var holds = await HoldsAsync(slot, readStartedAt);
        var seeded = holds
            .Where(hold => hold.ConsultantId == previousConsultant || hold.ConsultantId == nextConsultant || consultants.ContainsValue(hold.ConsultantId))
            .ToList();

        Assert.Equal(
            new[] { consultants["booked"], consultants["unknown"], consultants["pending"] }.Order(),
            seeded.Select(hold => hold.ConsultantId).Order());
        Assert.All(seeded, hold => Assert.Equal(slot, hold.Slot));
    }

    // A read begun within a minute of the settle may not show the meeting yet; only one begun later is trusted with it.
    [Theory]
    [InlineData(50, true)]
    [InlineData(70, false)]
    public async Task A_booked_attempt_settled_before_the_free_times_were_read_holds_its_consultant_only_within_a_minute(
        int secondsAfterTheSettle,
        bool held)
    {
        var consultantId = Guid.NewGuid();
        var slot = new MeetingSlot(WeekAheadStart, WeekAheadStart + HalfHour);
        await SeedAsync(NewEmail(), "booked", slot.StartsAt, endsAt: slot.EndsAt, consultantId: consultantId);

        var holds = await HoldsAsync(slot, DateTimeOffset.UtcNow.AddSeconds(secondsAfterTheSettle));

        Assert.Equal(held, holds.Any(hold => hold.ConsultantId == consultantId));
    }

    // The same minute for the second booking's recheck: only a read begun later is trusted to show the first meeting.
    [Theory]
    [InlineData(70, 0)]
    [InlineData(50, 1)]
    public async Task Another_person_at_an_overlapping_time_gets_a_booked_consultant_only_where_the_calendar_read_shows_the_meeting(
        int secondsAfterTheSettle,
        int secondConsultant)
    {
        var (firstEmail, secondEmail) = (NewEmail(), NewEmail());
        var consultants = NewConsultants();
        await BookAsync(new Link(BookedAhead(), consultants: consultants), firstEmail, startsAt: WeekAheadStart);
        var readStartedAt = DateTimeOffset.UtcNow.AddSeconds(secondsAfterTheSettle);

        var overlappingStart = WeekAheadStart.AddMinutes(15);
        var overlappingLink = new Link(BookedAhead(new MeetingSlot(overlappingStart, overlappingStart + HalfHour)), consultants: consultants, readStartedAt: readStartedAt);
        await BookAsync(overlappingLink, secondEmail, startsAt: overlappingStart);

        Assert.Equal(consultants[secondConsultant].Id, Assert.Single(await RowsOfAsync(secondEmail)).ConsultantId);
    }

    // The calendar answers no event once the consultant cancelled or deleted the meeting, and its new start once they moved it.
    [Theory]
    [InlineData(0, false)]
    [InlineData(15, true)]
    public async Task A_booked_meeting_its_consultant_cancelled_or_moved_is_cancelled_and_the_time_books(int minutesFromIt, bool moved)
    {
        var email = NewEmail();
        await SeedCalendarMeetingAsync(email);
        var requestedStart = WeekAheadStart.AddMinutes(minutesFromIt);
        var requestedSlot = new MeetingSlot(requestedStart, requestedStart + HalfHour);
        DateTimeOffset? meetingStart = moved ? WeekAheadStart.AddDays(1) : null;

        var booking = await BookAsync(new Link(BookedAhead(requestedSlot), meetingStart: () => Task.FromResult(meetingStart)), email, startsAt: requestedStart);

        Assert.Equal((MeetingBookingOutcome.Booked, requestedSlot), (booking.Outcome, booking.Slot));
        Assert.Equal(["booked", "cancelled"], await StatusesOfAsync(email));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(15, typeof(ConflictException))]
    public async Task A_booked_meeting_still_at_its_start_in_the_calendar_keeps_its_answer(int minutesFromIt, Type? refusalType)
    {
        var email = NewEmail();
        await SeedCalendarMeetingAsync(email);
        var requestedStart = WeekAheadStart.AddMinutes(minutesFromIt);
        var link = new Link(
            BookedAhead(new MeetingSlot(requestedStart, requestedStart + HalfHour)),
            meetingStart: () => Task.FromResult<DateTimeOffset?>(WeekAheadStart));

        var thrown = await Record.ExceptionAsync(() => BookAsync(link, email, startsAt: requestedStart));

        Assert.Equal(refusalType, thrown?.GetType());
        Assert.Equal(0, link.BookingCount);
        Assert.Equal(["blocked", "booked"], await StatusesOfAsync(email));
    }

    // Fail-closed: a calendar that fails, or a row with no event to look up, never frees the time.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task A_booked_meeting_the_calendar_cannot_show_gone_keeps_answering_already_booked(bool hasEvent, int issues)
    {
        var email = NewEmail();
        await SeedAsync(email, "booked", WeekAheadStart, endsAt: WeekAheadStart + HalfHour, consultantId: Guid.NewGuid(), calendarEventId: hasEvent ? CalendarEventId : null);
        var link = new Link(
            BookedAhead(),
            meetingStart: hasEvent ? () => throw new BadGatewayException(MeetingMessages.CalendarReadFailed, new TimeoutException()) : () => Task.FromResult<DateTimeOffset?>(null));

        var answer = await BookAsync(link, email, startsAt: WeekAheadStart);

        Assert.Equal(MeetingBookingOutcome.AlreadyBooked, answer.Outcome);
        Assert.Equal(["blocked", "booked"], await StatusesOfAsync(email));
        Assert.Equal(issues, _issues.Contexts.Count);
        Assert.All(_issues.Contexts, context => Assert.Equal(new Dictionary<string, object?> { ["causeType"] = nameof(TimeoutException) }, context));
    }

    // Another person's booking takes the reservation's lock, so a lookup made while holding it would wait on itself.
    [Fact]
    public async Task A_booked_meeting_is_looked_up_outside_the_reservations_transaction_and_lock()
    {
        var email = NewEmail();
        await SeedCalendarMeetingAsync(email);
        var otherStart = WeekAheadStart.AddHours(3);
        var link = new Link(BookedAhead(), meetingStart: async () =>
        {
            await BookAsync(new Link(BookedAhead(new MeetingSlot(otherStart, otherStart + HalfHour))), NewEmail(), startsAt: otherStart)
                .WaitAsync(HangTimeout, Cancellation);

            return null;
        });

        var booking = await BookAsync(link, email, startsAt: WeekAheadStart);

        Assert.Equal(MeetingBookingOutcome.Booked, booking.Outcome);
    }

    [Fact]
    public async Task A_booked_attempt_captures_the_booked_event_and_its_retry_nothing()
    {
        var email = NewEmail();

        await BookAsync(new Link(BookedAhead()), email, startsAt: WeekAheadStart, distinctId: DistinctId);
        await BookAsync(new Link(BookedAhead()), email, startsAt: WeekAheadStart, distinctId: DistinctId);

        var captured = Assert.Single(_analytics.Events);
        Assert.Equal((DistinctId, AnalyticsEvent.CalculatorMeetingBooked), (captured.DistinctId, captured.EventName));
        Assert.Equal(new Dictionary<string, object> { ["placement"] = "result_yes" }, captured.Properties);
    }

    [Fact]
    public async Task A_booking_carries_the_posthog_session_id_when_one_was_sent()
    {
        await BookAsync(new Link(BookedAhead()), NewEmail(), startsAt: WeekAheadStart, distinctId: DistinctId, sessionId: "session-1");

        var captured = Assert.Single(_analytics.Events);
        Assert.Equal(new Dictionary<string, object> { ["$session_id"] = "session-1", ["placement"] = "result_yes" }, captured.Properties);
    }

    [Theory]
    [InlineData(MeetingBookingStatus.Rejected, "rejected")]
    [InlineData(MeetingBookingStatus.Unknown, "unknown")]
    [InlineData(MeetingBookingStatus.Failed, "failed")]
    public async Task An_attempt_that_books_nothing_captures_the_failed_event_with_its_status_as_the_reason(MeetingBookingStatus status, string reason)
    {
        // A failed attempt is the scheduler throwing, so that case covers the capture in the catch.
        var link = status == MeetingBookingStatus.Failed
            ? new Link(Booked, () => throw new BadGatewayException(MeetingMessages.BookingNotSent))
            : new Link(MeetingBookingAttempt.NotBooked(status, new BadGatewayException("refused")));

        await Record.ExceptionAsync(() => BookAsync(link, NewEmail(), distinctId: DistinctId));
        var captured = Assert.Single(_analytics.Events);

        Assert.Equal((DistinctId, AnalyticsEvent.CalculatorMeetingBookingFailed), (captured.DistinctId, captured.EventName));
        Assert.Equal(new Dictionary<string, object> { ["placement"] = "result_yes", ["reason"] = reason }, captured.Properties);
    }

    [Fact]
    public async Task A_cancellation_the_caller_did_not_cause_captures_the_failed_event()
    {
        var timingOut = new Link(Booked, () => throw new TaskCanceledException());

        await Assert.ThrowsAsync<TaskCanceledException>(() => BookAsync(timingOut, NewEmail(), distinctId: DistinctId));
        var captured = Assert.Single(_analytics.Events);

        Assert.Equal(AnalyticsEvent.CalculatorMeetingBookingFailed, captured.EventName);
        Assert.Equal(new Dictionary<string, object> { ["placement"] = "result_yes", ["reason"] = "failed" }, captured.Properties);
    }

    [Fact]
    public async Task An_attempt_without_a_distinct_id_captures_nothing()
    {
        await BookAsync(new Link(Booked), NewEmail());

        Assert.Empty(_analytics.Events);
    }

    private static string NewEmail() => $"booker-{Guid.NewGuid():N}@finobo.dk";

    /// <summary>Two consultants no other test books, since a consultant taken at a time is taken for everyone.</summary>
    private static MeetingConsultant[] NewConsultants() => [new(Guid.NewGuid(), "Dennis"), new(Guid.NewGuid(), "Louise")];

    /// <summary>A meeting 90 days out, further than the retention, and the last instant of its day in Copenhagen that Postgres keeps.</summary>
    private static (DateTimeOffset StartsAt, DateTime DayEnd) FarOutMeeting()
    {
        // 00:30 in Copenhagen is the previous day in UTC, so a day taken in UTC ends a day early.
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Copenhagen).Date).AddDays(90);
        var local = day.ToDateTime(new TimeOnly(0, 30));

        return (
            new DateTimeOffset(local, Copenhagen.GetUtcOffset(local)),
            TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(23, 59, 59, 999, 999)), Copenhagen));
    }

    private static MeetingBookingAttempt BookedAhead(MeetingSlot? slot = null) =>
        MeetingBookingAttempt.Booked(
            new MeetingBooking(MeetingBookingOutcome.Booked, slot ?? new MeetingSlot(WeekAheadStart, WeekAheadStart + HalfHour), Consultant));

    private async Task<MeetingBooking> BookAsync(
        IMeetingScheduler link,
        string email,
        CancellationToken? callerToken = null,
        DateTimeOffset? startsAt = null,
        string? distinctId = null,
        string? sessionId = null)
    {
        await using var services = database.Scope();
        var meetings = new MeetingsService(
            link,
            services.ServiceProvider.GetRequiredService<IMeetingBookingRepository>(),
            new NoClosedDays(),
            new EveryConsultantBookable(),
            new NullMeetingInvitations(NullLogger<NullMeetingInvitations>.Instance),
            new NullHubSpotUpload(),
            EmailKey,
            _issues,
            new RequestAnalyticsService(_analytics, distinctId, sessionId),
            TimeProvider.System,
            NullLogger<MeetingsService>.Instance);

        // The sends go to null doubles, so they are dropped rather than run.
        return await meetings.BookAsync(
            new MeetingAttendee("Åse", "Bjørnholm", email, "+4522334455", HasMarketingConsent: true),
            startsAt ?? StartsAt,
            "result_yes",
            afterAnswer: _ => { },
            callerToken ?? Cancellation);
    }

    /// <summary>A row for <paramref name="email"/> in the shape the status check asks of <paramref name="status"/>, any lease run out.</summary>
    private Task SeedAsync(
        string email,
        string status,
        DateTimeOffset startsAt,
        DateTime? expiresAt = null,
        DateTimeOffset? endsAt = null,
        Guid? consultantId = null,
        string? calendarEventId = null) =>
        database.AddAsServiceRole(
            context => context.MeetingBookings.Add(new StoredAttempt
            {
                EmailKey = EmailKey.Of(email),
                StartsAt = startsAt.UtcDateTime,
                Status = status,
                LeaseExpiresAt = status == "pending" ? DateTime.UtcNow.AddMinutes(-1) : null,
                ResolvedAt = status == "pending" ? null : DateTime.UtcNow,
                EndsAt = endsAt?.UtcDateTime,
                ConsultantId = consultantId,
                CalendarEventId = calendarEventId,
                ExpiresAt = expiresAt ?? DateTime.UtcNow.AddDays(30),
            }),
            Cancellation);

    /// <summary>A meeting of <paramref name="email"/>'s booked a week ahead, with its event in a consultant's calendar.</summary>
    private Task SeedCalendarMeetingAsync(string email) =>
        SeedAsync(email, "booked", WeekAheadStart, endsAt: WeekAheadStart + HalfHour, consultantId: Guid.NewGuid(), calendarEventId: CalendarEventId);

    private Task<IReadOnlyList<MeetingConsultantHold>> HoldsAsync(MeetingSlot slot, DateTimeOffset readStartedAt) =>
        database.InScopeAsync<IMeetingBookingRepository, IReadOnlyList<MeetingConsultantHold>>(
            attempts => attempts.ListHoldsAsync(slot.StartsAt, slot.EndsAt, readStartedAt, Cancellation));

    private Task<int> RunOutLeaseAsync(string email)
    {
        var key = EmailKey.Of(email);

        return database.QueryAsServiceRole(services => services.Context().MeetingBookings
            .Where(row => row.EmailKey == key)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.LeaseExpiresAt, DateTime.UtcNow.AddMinutes(-1)), Cancellation));
    }

    private async Task<string[]> StatusesOfAsync(string email) =>
        [.. (await RowsOfAsync(email)).Select(row => row.Status).Order(StringComparer.Ordinal)];

    private Task<List<StoredAttempt>> RowsOfAsync(string email)
    {
        var key = EmailKey.Of(email);

        return database.QueryAsServiceRole(services => services.Context().MeetingBookings
            .AsNoTracking()
            .Where(row => row.EmailKey == key)
            .ToListAsync(Cancellation));
    }

    /// <summary>An issue tracker that keeps each error's context.</summary>
    private sealed class RecordingIssues : IIssueReporter
    {
        /// <summary>The context of every error captured, in order.</summary>
        internal List<IReadOnlyDictionary<string, object?>?> Contexts { get; } = [];

        public void CaptureWarning(string message, IReadOnlyDictionary<string, object?>? context = null)
        {
        }

        public void CaptureError(string message, IReadOnlyDictionary<string, object?>? context = null) => Contexts.Add(context);
    }

    /// <summary>An analytics client that keeps every event it is asked to capture.</summary>
    private sealed class RecordingAnalytics : IAnalyticsClient
    {
        /// <summary>Every event captured, in order.</summary>
        internal List<(string DistinctId, string EventName, IReadOnlyDictionary<string, object>? Properties)> Events { get; } = [];

        public void Capture(string distinctId, string eventName, IReadOnlyDictionary<string, object>? properties = null) =>
            Events.Add((distinctId, eventName, properties));
    }

    /// <summary>
    /// A meeting link that reserves the slot of <paramref name="attempt"/>'s meeting, or the half hour at the start where
    /// it has none, and answers every booking it reserves with <paramref name="attempt"/>, after <paramref name="whileAsked"/>.
    /// </summary>
    /// <param name="consultants">Offered for every booking; two of its own where none are given.</param>
    /// <param name="readStartedAt">When the read of their calendars began; where not given, before any booking, so every booked attempt holds.</param>
    /// <param name="meetingStart">Answers each lookup of a booked meeting's event; a lookup where none is given fails the test.</param>
    private sealed class Link(
        MeetingBookingAttempt attempt,
        Func<Task>? whileAsked = null,
        Func<Task>? beforeReserve = null,
        MeetingConsultant[]? consultants = null,
        DateTimeOffset? readStartedAt = null,
        Func<Task<DateTimeOffset?>>? meetingStart = null) : IMeetingScheduler
    {
        private readonly MeetingConsultant[] _consultants = consultants ?? NewConsultants();

        private int _bookingCount;

        /// <summary>How many bookings were answered.</summary>
        public int BookingCount => _bookingCount;

        public Task<MeetingFreeTimes> GetFreeTimesAsync(DateOnly month, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<MeetingConsultant>> GetConsultantsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MeetingConsultant>>(_consultants);

        public Task<string?> GetPhotoAsync(Guid consultantId, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(null);

        public Task<DateTimeOffset?> FindMeetingStartAsync(Guid consultantId, string calendarEventId, CancellationToken cancellationToken) =>
            meetingStart is null ? throw new NotSupportedException() : meetingStart();

        public async Task<MeetingBookingAttempt> BookAsync(
            Guid attemptId,
            MeetingAttendee attendee,
            DateTimeOffset startsAt,
            Func<MeetingSlot, IReadOnlyList<MeetingConsultant>, DateTimeOffset, Task<MeetingReservationAnswer>> reserve,
            CancellationToken cancellationToken)
        {
            await (beforeReserve?.Invoke() ?? Task.CompletedTask);

            var slot = attempt.Booking?.Slot ?? new MeetingSlot(startsAt, startsAt + HalfHour);

            if ((await reserve(slot, _consultants, readStartedAt ?? DateTimeOffset.MinValue)).Refusal is { } refusal)
            {
                return refusal;
            }

            await (whileAsked?.Invoke() ?? Task.CompletedTask);
            Interlocked.Increment(ref _bookingCount);

            return attempt;
        }
    }

    /// <summary>No closed day, so a booking's date, which follows the clock, never meets one the schema script seeds.</summary>
    private sealed class NoClosedDays : IMeetingClosedDayRepository
    {
        public Task<IReadOnlySet<DateOnly>> ListClosedDaysAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DateOnly>>(new HashSet<DateOnly>());
    }

    /// <summary>A consultant table where every consultant asked about can be booked on any day and has a row, so these tests read only the attempt log.</summary>
    private sealed class EveryConsultantBookable : IFinoboConsultantRepository
    {
        /// <summary>The first name and photo every consultant's row answers.</summary>
        internal static MeetingConsultant Row(Guid id) => new(id, "Dennis", Photo: "data:image/png;base64,cGhvdG8=");

        public Task<MeetingConsultant?> FindConsultantAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<MeetingConsultant?>(Row(id));

        public Task SavePhotoAsync(Guid id, string? photo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<MeetingConsultantDates>> ListBookableDatesAsync(IReadOnlyCollection<Guid> consultantIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MeetingConsultantDates>>([.. consultantIds.Select(id => new MeetingConsultantDates(id, DateOnly.MinValue, InactiveFrom: null))]);

        public Task<string?> FindOwnerIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string?> SaveMemberAsync(MeetingConsultant member, DateOnly? activeFrom, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SaveOwnerIdAsync(Guid id, string ownerId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
