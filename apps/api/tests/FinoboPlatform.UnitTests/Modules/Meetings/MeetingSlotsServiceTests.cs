using System.Globalization;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Meetings;

/// <summary>The free times the slots endpoint answers: the scheduler's, less the times our own attempts hold a consultant for and the days outside a consultant's dates.</summary>
public sealed class MeetingSlotsServiceTests
{
    // Friday 23 October 2026 at 08:00.
    private static readonly DateTimeOffset Now = new(2026, 10, 23, 8, 0, 0, TimeSpan.FromHours(2));

    private static readonly MeetingSlot MondayAtTen = MeetingHours.SlotAt(new DateTimeOffset(2026, 10, 26, 10, 0, 0, TimeSpan.FromHours(1)));

    private static readonly MeetingConsultant Dennis = new(Guid.NewGuid(), "Dennis");

    private static readonly MeetingConsultant Louise = new(Guid.NewGuid(), "Louise");

    /// <summary>When the scheduler's read began, as a cached read's start lies before the request.</summary>
    private static readonly DateTimeOffset ReadStartedAt = Now.AddMinutes(-15);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_time_stays_while_a_consultant_free_at_it_is_held_by_none_of_our_attempts()
    {
        var slots = await SlotsAsync(new FreeAtMondayTen(), new MeetingConsultantHold(Dennis.Id, MondayAtTen));

        Assert.Equal([MondayAtTen], slots);
    }

    [Fact]
    public async Task A_time_goes_once_our_attempts_hold_every_consultant_free_at_it()
    {
        // Louise's hold starts a quarter past, so it overlaps the time without sharing its start.
        var slots = await SlotsAsync(
            new FreeAtMondayTen(),
            new MeetingConsultantHold(Dennis.Id, MondayAtTen),
            new MeetingConsultantHold(Louise.Id, MeetingHours.SlotAt(MondayAtTen.StartsAt.AddMinutes(15))));

        Assert.Empty(slots);
    }

    // Every consultant held right up to the time, or from its end, so only the half-open overlap keeps it.
    [Theory]
    [InlineData(-30)]
    [InlineData(30)]
    public async Task A_hold_that_only_touches_the_time_leaves_it_free(int minutesFromTheTime)
    {
        var touching = MeetingHours.SlotAt(MondayAtTen.StartsAt.AddMinutes(minutesFromTheTime));

        var slots = await SlotsAsync(
            new FreeAtMondayTen(), new MeetingConsultantHold(Dennis.Id, touching), new MeetingConsultantHold(Louise.Id, touching));

        Assert.Equal([MondayAtTen], slots);
    }

    // Louise has no dates, so the time stays only while Dennis's include its day, Monday 26 October.
    [Theory]
    [InlineData(0, null, true)]
    [InlineData(1, null, false)]
    [InlineData(-7, 0, false)]
    [InlineData(-7, 1, true)]
    public async Task A_consultant_counts_from_their_start_and_before_their_end(int startDays, int? endDays, bool offered)
    {
        var monday = MeetingCalendar.DayOf(MondayAtTen.StartsAt);
        var consultants = new ScriptedFinoboConsultantRepository
        {
            BookableDates = { new(Dennis.Id, monday.AddDays(startDays), endDays is { } end ? monday.AddDays(end) : null) },
        };

        var slots = await Service(new FreeAtMondayTen(), new ScriptedMeetingBookingRepository(), consultants).GetSlotsAsync(0, Cancellation);

        MeetingSlot[] expected = offered ? [MondayAtTen] : [];
        Assert.Equal(expected, slots);
    }

    // Louise has dates but is held at the time, and Dennis, free there, has none.
    [Fact]
    public async Task A_consultants_dates_count_for_no_one_else()
    {
        var consultants = new ScriptedFinoboConsultantRepository { BookableDates = { new(Louise.Id, DateOnly.MinValue, InactiveFrom: null) } };
        var attempts = new ScriptedMeetingBookingRepository(new MeetingConsultantHold(Louise.Id, MondayAtTen));

        Assert.Empty(await Service(new FreeAtMondayTen(), attempts, consultants).GetSlotsAsync(0, Cancellation));
    }

    [Fact]
    public async Task The_dates_are_read_on_every_call_so_a_consultant_given_dates_counts_at_the_next()
    {
        var consultants = new ScriptedFinoboConsultantRepository();
        var service = Service(new FreeAtMondayTen(), new ScriptedMeetingBookingRepository(), consultants);

        var slotsWithoutDates = await service.GetSlotsAsync(0, Cancellation);
        consultants.BookableDates.Add(new(Louise.Id, DateOnly.MinValue, InactiveFrom: null));

        Assert.Empty(slotsWithoutDates);
        Assert.Equal([MondayAtTen], await service.GetSlotsAsync(0, Cancellation));
    }

    [Fact]
    public async Task The_holds_are_read_from_the_first_time_left_to_the_end_of_the_last()
    {
        var attempts = new ScriptedMeetingBookingRepository();
        var service = Service(new FreeAtMondayTen(), attempts);

        await service.GetSlotsAsync(0, Cancellation);

        // Past the notice on Friday 23 October, to the end of Saturday 31 October's last half hour.
        Assert.Equal(
            (new DateTimeOffset(2026, 10, 23, 8, 30, 0, TimeSpan.FromHours(2)), new DateTimeOffset(2026, 10, 31, 20, 0, 0, TimeSpan.FromHours(1))),
            attempts.HoldsWindow);
    }

    [Fact]
    public async Task The_holds_are_read_against_the_start_of_the_schedulers_read_not_the_request()
    {
        var attempts = new ScriptedMeetingBookingRepository();

        await Service(new FreeAtMondayTen(), attempts).GetSlotsAsync(0, Cancellation);

        Assert.Equal(ReadStartedAt, attempts.HoldsReadStartedAt);
    }

    [Fact]
    public async Task A_month_wholly_past_the_horizon_is_empty_without_asking_the_scheduler()
    {
        var scheduler = new FreeAtMondayTen();
        var service = Service(scheduler, new ScriptedMeetingBookingRepository());

        Assert.Empty(await service.GetSlotsAsync(MeetingHours.HorizonMonths + 1, Cancellation));
        Assert.Empty(scheduler.Months);
    }

    // Mid-month, before the first month's first opening hour and after its last time, so the horizon's month or the current one has none left.
    [Theory]
    [InlineData("2026-10-23T08:00:00+02:00")]
    [InlineData("2026-10-01T07:00:00+02:00")]
    [InlineData("2026-10-31T19:45:00+01:00")]
    public async Task The_months_with_slots_left_are_the_ones_requests_over_every_month_offset_ask_the_scheduler_for(string instant)
    {
        var now = DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);
        var scheduler = new FreeAtMondayTen();
        var service = Service(scheduler, new ScriptedMeetingBookingRepository(), clock: new FixedClock(now));

        for (var monthOffset = 0; monthOffset <= MeetingCalendar.MaxMonthOffset; monthOffset++)
        {
            await service.GetSlotsAsync(monthOffset, Cancellation);
        }

        Assert.NotEmpty(scheduler.Months);
        Assert.Equal(scheduler.Months, MeetingSlotsService.MonthsWithSlotsLeft(now));
    }

    private static Task<IReadOnlyList<MeetingSlot>> SlotsAsync(FreeAtMondayTen scheduler, params MeetingConsultantHold[] holds) =>
        Service(scheduler, new ScriptedMeetingBookingRepository(holds)).GetSlotsAsync(0, Cancellation);

    /// <summary>The service over no closed day, and over <paramref name="consultants"/>, or Dennis and Louise both bookable.</summary>
    private static MeetingSlotsService Service(
        FreeAtMondayTen scheduler,
        ScriptedMeetingBookingRepository attempts,
        ScriptedFinoboConsultantRepository? consultants = null,
        TimeProvider? clock = null) =>
        new(
            scheduler,
            new ScriptedMeetingClosedDayRepository(),
            attempts,
            consultants ?? ScriptedFinoboConsultantRepository.Bookable(Dennis.Id, Louise.Id),
            clock ?? new FixedClock(Now));

    /// <summary>A link where Dennis and Louise are both free at Monday's ten and at no other time.</summary>
    private sealed class FreeAtMondayTen : IMeetingScheduler
    {
        /// <summary>The month of each free times read, in order.</summary>
        internal List<DateOnly> Months { get; } = [];

        public Task<MeetingFreeTimes> GetFreeTimesAsync(DateOnly month, CancellationToken cancellationToken)
        {
            Months.Add(month);
            IReadOnlySet<DateTimeOffset> freeStarts = new HashSet<DateTimeOffset> { MondayAtTen.StartsAt };

            return Task.FromResult(new MeetingFreeTimes(ReadStartedAt, [new(Dennis, freeStarts), new(Louise, freeStarts)]));
        }

        public Task<IReadOnlyList<MeetingConsultant>> GetConsultantsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string?> GetPhotoAsync(Guid consultantId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DateTimeOffset?> FindMeetingStartAsync(Guid consultantId, string calendarEventId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MeetingBookingAttempt> BookAsync(
            Guid attemptId,
            MeetingAttendee attendee,
            DateTimeOffset startsAt,
            Func<MeetingSlot, IReadOnlyList<MeetingConsultant>, DateTimeOffset, Task<MeetingReservationAnswer>> reserve,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
