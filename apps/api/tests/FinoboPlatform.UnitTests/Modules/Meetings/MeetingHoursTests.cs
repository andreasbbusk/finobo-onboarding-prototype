using System.Globalization;
using FinoboPlatform.Core.Modules.Meetings;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Meetings;

/// <summary>The half-hour grid in Copenhagen opening hours, between the notice and the horizon.</summary>
public sealed class MeetingHoursTests
{
    private static readonly DateTimeOffset TuesdayMorning = At("2026-11-03T07:00:00+01:00");

    [Fact]
    public void Every_day_weekends_included_offers_every_half_hour_from_8_to_a_last_start_at_19_30()
    {
        var slots = MeetingHours.SlotsIn(TuesdayMorning, 0);
        var restOfNovember = MeetingCalendar.Days(new DateOnly(2026, 11, 3), new DateOnly(2026, 12, 1));

        Assert.All(restOfNovember, day => Assert.Equal(Grid("08:00", "19:30"), StartsOn(slots, day)));
        Assert.All(slots, slot => Assert.Equal(slot.StartsAt + TimeSpan.FromMinutes(30), slot.EndsAt));
    }

    [Theory]
    [InlineData("2026-11-04T10:00:00+01:00", "2026-11-04T10:30:00+01:00")]
    [InlineData("2026-11-04T10:01:00+01:00", "2026-11-04T11:00:00+01:00")]
    [InlineData("2026-11-04T19:01:00+01:00", "2026-11-05T08:00:00+01:00")]
    public void The_first_start_is_at_least_30_minutes_ahead(string now, string firstStart)
    {
        Assert.Equal(At(firstStart), MeetingHours.SlotsIn(At(now), 0)[0].StartsAt);
    }

    [Fact]
    public void Every_start_is_before_the_horizon_two_months_out_and_a_month_past_it_is_empty()
    {
        var now = At("2026-11-04T10:00:00+01:00");

        Assert.Equal(At("2027-01-04T09:30:00+01:00"), MeetingHours.SlotsIn(now, 2)[^1].StartsAt);
        Assert.Empty(MeetingHours.SlotsIn(now, 3));
    }

    // 3 September is summer time and 3 November is not, so two months counted in UTC end an hour early.
    [Fact]
    public void The_horizon_is_two_months_out_on_the_copenhagen_clock_across_a_summer_time_change()
    {
        var slots = MeetingHours.SlotsIn(At("2026-09-03T09:00:00+02:00"), 2);

        Assert.Equal([new TimeOnly(8, 0), new TimeOnly(8, 30)], StartsOn(slots, new DateOnly(2026, 11, 3)));
    }

    // Summer time ends at 03:00 on Sunday 25 October 2026, before its first start, so Saturday is +02:00 and Sunday +01:00.
    [Fact]
    public void Opening_hours_are_copenhagen_wall_clock_on_both_sides_of_the_end_of_summer_time()
    {
        var slots = MeetingHours.SlotsIn(At("2026-10-22T18:00:00+02:00"), 0);

        Assert.Equal(At("2026-10-22T18:30:00+02:00"), slots[0].StartsAt);
        Assert.All(slots.Where(slot => slot.StartsAt.Day == 24), slot => Assert.Equal(TimeSpan.FromHours(2), slot.StartsAt.Offset));
        Assert.Equal(Grid("08:00", "19:30"), StartsOn(slots, new DateOnly(2026, 10, 25)));
        Assert.All(slots.Where(slot => slot.StartsAt.Day == 25), slot => Assert.Equal(TimeSpan.FromHours(1), slot.StartsAt.Offset));
    }

    private static DateTimeOffset At(string instant) => DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);

    private static TimeOnly[] StartsOn(IReadOnlyList<MeetingSlot> slots, DateOnly day) =>
        [.. slots.Where(slot => DateOnly.FromDateTime(slot.StartsAt.DateTime) == day).Select(slot => TimeOnly.FromDateTime(slot.StartsAt.DateTime))];

    private static TimeOnly[] Grid(string first, string last)
    {
        var (start, end) = (TimeOnly.Parse(first, CultureInfo.InvariantCulture), TimeOnly.Parse(last, CultureInfo.InvariantCulture));

        return [.. Enumerable.Range(0, (int)((end - start) / TimeSpan.FromMinutes(30)) + 1).Select(step => start.AddMinutes(30 * step))];
    }
}
