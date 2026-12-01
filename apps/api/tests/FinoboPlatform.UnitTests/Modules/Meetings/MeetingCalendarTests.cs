using System.Globalization;
using FinoboPlatform.Core.Modules.Meetings;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Meetings;

/// <summary>The meeting calendar's months, counted in Copenhagen rather than in UTC.</summary>
public sealed class MeetingCalendarTests
{
    // 23:30 UTC on 31 October is 00:30 on 1 November in Copenhagen.
    [Theory]
    [InlineData("2026-10-31T22:30:00Z", 0, "2026-10-01")]
    [InlineData("2026-10-31T23:30:00Z", 0, "2026-11-01")]
    [InlineData("2026-10-31T23:30:00Z", 1, "2026-12-01")]
    [InlineData("2026-12-31T23:30:00Z", 12, "2028-01-01")]
    public void A_month_is_counted_from_the_copenhagen_date_of_the_instant(string instant, int monthOffset, string expected) =>
        Assert.Equal(
            DateOnly.Parse(expected, CultureInfo.InvariantCulture),
            MeetingCalendar.MonthStart(DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture), monthOffset));
}
