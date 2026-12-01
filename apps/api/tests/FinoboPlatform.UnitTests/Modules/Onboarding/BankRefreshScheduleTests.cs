using System.Globalization;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Onboarding;

// 05:00 in Copenhagen is 04:00Z in winter and 03:00Z in summer; in 2026 the clocks change on 29 March and 25 October.
public sealed class BankRefreshScheduleTests
{
    [Theory]
    [InlineData("2026-11-03T03:59:59Z", "2026-11-03T03:59:59Z", false)]
    [InlineData("2026-11-03T03:59:59Z", "2026-11-03T04:00:00Z", true)]
    [InlineData("2026-11-03T04:00:00Z", "2026-11-04T03:59:59Z", false)]
    [InlineData("2026-11-03T04:00:00Z", "2026-11-04T04:00:00Z", true)]
    [InlineData("2026-07-01T03:00:00Z", "2026-07-02T02:59:59Z", false)]
    [InlineData("2026-07-01T03:00:00Z", "2026-07-02T03:00:00Z", true)]
    // Spring: 23 hours from one 05:00 to the next.
    [InlineData("2026-03-28T04:00:00Z", "2026-03-29T02:59:59Z", false)]
    [InlineData("2026-03-28T04:00:00Z", "2026-03-29T03:00:00Z", true)]
    // Autumn: 25 hours, so a day after the refresh the rows are still fresh.
    [InlineData("2026-10-24T03:00:00Z", "2026-10-25T03:59:59Z", false)]
    [InlineData("2026-10-24T03:00:00Z", "2026-10-25T04:00:00Z", true)]
    public void Stored_rows_go_stale_at_the_next_05_00_in_Copenhagen(string refreshedAt, string now, bool stale)
    {
        Assert.Equal(stale, BankRefreshSchedule.IsStale(Instant(refreshedAt), Instant(now)));
    }

    [Fact]
    public void An_empty_table_is_always_stale()
    {
        Assert.True(BankRefreshSchedule.IsStale(refreshedAt: null, Instant("2026-11-03T04:00:00Z")));
    }

    [Theory]
    [InlineData("2026-11-03T03:59:59Z", "2026-11-03T04:00:00Z")]
    [InlineData("2026-11-03T04:00:00Z", "2026-11-04T04:00:00Z")]
    [InlineData("2026-03-28T04:00:00Z", "2026-03-29T03:00:00Z")]
    [InlineData("2026-10-24T03:00:00Z", "2026-10-25T04:00:00Z")]
    public void The_next_refresh_is_the_first_05_00_in_Copenhagen_after_now(string now, string expected)
    {
        Assert.Equal(Instant(expected), BankRefreshSchedule.NextDueAt(Instant(now)));
    }

    private static DateTimeOffset Instant(string iso) =>
        DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
