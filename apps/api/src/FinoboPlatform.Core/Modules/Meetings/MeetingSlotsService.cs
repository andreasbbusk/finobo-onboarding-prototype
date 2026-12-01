using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>The meeting link's free times: past the notice, before the horizon, on no closed day, and with a consultant left within their dates. See <c>docs/api/modules/meetings.md</c>.</summary>
public sealed class MeetingSlotsService(
    IMeetingScheduler scheduler,
    IMeetingClosedDayRepository closedDayRepository,
    IMeetingBookingRepository attempts,
    IFinoboConsultantRepository consultantRepository,
    TimeProvider clock)
{
    /// <summary>The free times in the month <paramref name="monthOffset"/> months past the current one, earliest first.</summary>
    public async Task<IReadOnlyList<MeetingSlot>> GetSlotsAsync(int monthOffset, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var slots = await WithoutClosedDaysAsync(MeetingHours.SlotsIn(now, monthOffset), cancellationToken);

        // A month with no time left, one wholly past the horizon included, asks the scheduler nothing.
        if (slots.Count == 0)
        {
            return [];
        }

        var freeTimes = await scheduler.GetFreeTimesAsync(MeetingCalendar.MonthStart(now, monthOffset), cancellationToken);

        // Against the read's start, not now: the free times may be a cached read that missed a later booking.
        var holds = await attempts.ListHoldsAsync(
            slots.Min(slot => slot.StartsAt), slots.Max(slot => slot.EndsAt), freeTimes.ReadStartedAt, cancellationToken);

        // Read on every call, never cached, so a changed date takes effect at once.
        var dates = await consultantRepository.ListBookableDatesAsync([.. freeTimes.Consultants.Select(consultant => consultant.Consultant.Id)], cancellationToken);

        return [.. slots.Where(slot => freeTimes.Consultants.Any(consultant => IsFreeAt(consultant, slot, holds, dates)))];
    }

    /// <summary>The first day of each month up to the horizon with a time left at <paramref name="now"/>, the closed days aside: the months <see cref="GetSlotsAsync"/> asks the scheduler for.</summary>
    public static IReadOnlyList<DateOnly> MonthsWithSlotsLeft(DateTimeOffset now) =>
    [
        .. Enumerable.Range(0, MeetingHours.HorizonMonths + 1)
            .Where(monthOffset => MeetingHours.SlotsIn(now, monthOffset).Count > 0)
            .Select(monthOffset => MeetingCalendar.MonthStart(now, monthOffset)),
    ];

    private static bool IsFreeAt(
        MeetingConsultantFreeTimes consultant,
        MeetingSlot slot,
        IReadOnlyList<MeetingConsultantHold> holds,
        IReadOnlyList<MeetingConsultantDates> dates) =>
        consultant.FreeStarts.Contains(slot.StartsAt)
        && MeetingConsultantDates.AllowBookingAt(dates, consultant.Consultant.Id, slot.StartsAt)
        && !holds.Any(hold => hold.ConsultantId == consultant.Consultant.Id && hold.Slot.StartsAt < slot.EndsAt && slot.StartsAt < hold.Slot.EndsAt);

    // Read on every call, never cached, so a row added or removed takes effect at once.
    private async Task<IReadOnlyList<MeetingSlot>> WithoutClosedDaysAsync(IReadOnlyList<MeetingSlot> slots, CancellationToken cancellationToken)
    {
        if (slots.Count == 0)
        {
            return slots;
        }

        var first = MeetingCalendar.DayOf(slots.Min(slot => slot.StartsAt));
        var last = MeetingCalendar.DayOf(slots.Max(slot => slot.StartsAt));
        var closedDays = await closedDayRepository.ListClosedDaysAsync(first, last, cancellationToken);

        return [.. slots.Where(slot => !closedDays.Contains(MeetingCalendar.DayOf(slot.StartsAt)))];
    }
}
