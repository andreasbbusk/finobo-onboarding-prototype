using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Meetings;

/// <summary>The stub scheduler both meetings endpoints answer from, which books behind the same guard.</summary>
public sealed class StubMeetingSchedulerTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 11, 3, 10, 0, 0, TimeSpan.FromHours(1));

    private static readonly MeetingAttendee Attendee = new("Åse", "Bjørnholm", "booker@finobo.dk", "+4522334455", HasMarketingConsent: true);

    [Fact]
    public async Task A_booking_the_reservation_refuses_answers_that_refusal_and_books_nothing()
    {
        var refusal = MeetingBookingAttempt.NotBooked(
            MeetingBookingStatus.Blocked, new ConflictException(MeetingMessages.OverlappingMeeting));
        var reservedSlots = new List<MeetingSlot>();

        var attempt = await BookAsync(reservedSlots, _ => MeetingReservationAnswer.Refused(refusal));

        Assert.Same(refusal, attempt);
        var reservedSlot = Assert.Single(reservedSlots);
        Assert.Equal(StartsAt, reservedSlot.StartsAt);
        Assert.True(reservedSlot.EndsAt > reservedSlot.StartsAt);
    }

    [Fact]
    public async Task A_booking_is_booked_on_the_reserved_slot_with_the_consultant_reserved_of_its_two()
    {
        var reservedSlots = new List<MeetingSlot>();
        IReadOnlyList<MeetingConsultant> candidates = [];

        var attempt = await BookAsync(reservedSlots, offered =>
        {
            candidates = offered;
            return MeetingReservationAnswer.Reserved(offered[^1]);
        });

        Assert.Equal(2, candidates.DistinctBy(candidate => candidate.Id).Count());
        Assert.Equal(new MeetingBooking(MeetingBookingOutcome.Booked, Assert.Single(reservedSlots), candidates[^1]), attempt.Booking);
    }

    private static Task<MeetingBookingAttempt> BookAsync(
        List<MeetingSlot> reservedSlots,
        Func<IReadOnlyList<MeetingConsultant>, MeetingReservationAnswer> answer) =>
        new StubMeetingScheduler(TimeProvider.System).BookAsync(
            Guid.NewGuid(),
            Attendee,
            StartsAt,
            (requestedSlot, candidates, _) =>
            {
                reservedSlots.Add(requestedSlot);
                return Task.FromResult(answer(candidates));
            },
            TestContext.Current.CancellationToken);
}
