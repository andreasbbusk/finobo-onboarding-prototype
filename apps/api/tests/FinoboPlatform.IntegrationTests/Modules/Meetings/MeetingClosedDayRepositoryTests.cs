using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Meetings;

/// <summary>The closed days in <c>platform.meeting_closed_day</c>, as the schema script seeds them and the API reads them.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class MeetingClosedDayRepositoryTests(PlatformDatabaseFixture database)
{
    /// <summary>Postgres's refusal of a statement the current role holds no privilege for.</summary>
    private const string InsufficientPrivilege = "42501";

    /// <summary>Skærtorsdag, langfredag, 2. påskedag, Kristi himmelfartsdag and 2. pinsedag, 2026 to 2030.</summary>
    private static readonly DateOnly[] MovableClosedDays =
    [
        new(2026, 4, 2), new(2026, 4, 3), new(2026, 4, 6), new(2026, 5, 14), new(2026, 5, 25),
        new(2027, 3, 25), new(2027, 3, 26), new(2027, 3, 29), new(2027, 5, 6), new(2027, 5, 17),
        new(2028, 4, 13), new(2028, 4, 14), new(2028, 4, 17), new(2028, 5, 25), new(2028, 6, 5),
        new(2029, 3, 29), new(2029, 3, 30), new(2029, 4, 2), new(2029, 5, 10), new(2029, 5, 21),
        new(2030, 4, 18), new(2030, 4, 19), new(2030, 4, 22), new(2030, 5, 30), new(2030, 6, 10),
    ];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_the_whole_seed_from_its_first_day_through_its_last()
    {
        var closedDays = await database.InScopeAsync<IMeetingClosedDayRepository, IReadOnlySet<DateOnly>>(
            repository => repository.ListClosedDaysAsync(new DateOnly(2026, 4, 2), new DateOnly(2031, 1, 1), Cancellation));

        // Both ends are seeded days, so each bound is inclusive. Grundlovsdag, 5 June, is absent but in 2028, as 2. pinsedag.
        DateOnly[] expected =
        [
            .. MovableClosedDays,
            .. Enumerable.Range(2026, 5).SelectMany(year =>
                Enumerable.Range(24, 8).Select(day => new DateOnly(year, 12, day)).Append(new DateOnly(year + 1, 1, 1))),
        ];

        Assert.Equal(70, closedDays.Count);
        Assert.Equal(expected.Order(), closedDays.Order());
    }

    [Fact]
    public async Task A_day_added_with_sql_as_the_definer_is_read_on_the_next_read()
    {
        var day = new DateOnly(2099, 3, 4);
        var closedDaysBeforeInsert = await ClosedDaysOnAsync(day);

        await database.AsDefinerAsync("insert into platform.meeting_closed_day (day, name) values ('2099-03-04', 'Lukket')");
        try
        {
            Assert.Empty(closedDaysBeforeInsert);
            Assert.Equal([day], await ClosedDaysOnAsync(day));
        }
        finally
        {
            await database.AsDefinerAsync("delete from platform.meeting_closed_day where day = '2099-03-04'");
        }
    }

    [Theory]
    [InlineData("insert into platform.meeting_closed_day (day, name) values ('2099-01-02', 'Lukket')")]
    [InlineData("update platform.meeting_closed_day set name = 'Lukket' where day = '2026-12-24'")]
    [InlineData("delete from platform.meeting_closed_day where day = '2026-12-24'")]
    public async Task The_api_may_read_the_closed_days_but_not_write_one(string statement)
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsServiceRole(services =>
            services.Context().Database.ExecuteSqlRawAsync(statement, Cancellation)));

        Assert.Equal(InsufficientPrivilege, refusal.SqlState);
    }

    private Task<IReadOnlySet<DateOnly>> ClosedDaysOnAsync(DateOnly day) =>
        database.InScopeAsync<IMeetingClosedDayRepository, IReadOnlySet<DateOnly>>(
            repository => repository.ListClosedDaysAsync(day, day, Cancellation));
}
