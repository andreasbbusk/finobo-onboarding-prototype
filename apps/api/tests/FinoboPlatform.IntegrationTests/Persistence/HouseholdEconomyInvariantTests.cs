using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The household-economy migration's invariants, against real Postgres: caps, income
/// bounds, that only the latest row's amounts may change, that an adult cannot become
/// a child, and that a child never gets an economy row. Policy isolation covers
/// <c>economy: select household</c>; this is the write half of slice 2's stop-when.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdEconomyInvariantTests(PlatformDatabaseFixture database)
{
    private const string CheckViolation = "23514";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_linked_adult_has_no_economy_until_a_zero_pair_is_saved()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var before = await database.QueryAsServiceRole(services => services.Context().Economies
            .CountAsync(row => row.PersonId == subject.PersonId, Cancellation));

        Assert.Equal(0, before);

        await InsertFiguresAsync(subject.PersonId, 0, 0);

        var figures = await database.QueryAsServiceRole(services => services.Context().Economies
            .Where(row => row.PersonId == subject.PersonId)
            .Select(row => new { row.GrossIncomeMonthly, row.NetIncomeMonthly })
            .SingleAsync(Cancellation));

        Assert.Equal(0m, figures.GrossIncomeMonthly);
        Assert.Equal(0m, figures.NetIncomeMonthly);
    }

    [Fact]
    public async Task A_third_adult_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => InsertPeopleAsync(subject.HouseholdId, isChild: false, count: 1));

        Assert.Equal(CheckViolation, SqlStateOf(refusal));
    }

    [Fact]
    public async Task An_eleventh_child_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        await InsertPeopleAsync(subject.HouseholdId, isChild: true, count: HouseholdFieldRules.MaxChildren);

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => InsertPeopleAsync(subject.HouseholdId, isChild: true, count: 1));

        Assert.Equal(CheckViolation, SqlStateOf(refusal));
    }

    [Fact]
    public async Task An_economy_row_on_a_child_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var childId = Guid.NewGuid();

        await database.AddAsServiceRole(
            db => db.People.Add(new Person { Id = childId, HouseholdId = subject.HouseholdId, IsChild = true }),
            Cancellation);

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => database.AddAsServiceRole(
                db => db.Economies.Add(new Economy { PersonId = childId }),
                Cancellation));

        Assert.Equal(CheckViolation, SqlStateOf(refusal));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(PersonFieldRules.MaxIncomeMonthlyDkk + 1, 0)]
    public async Task Invalid_income_figures_are_refused(int gross, int net)
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<DbUpdateException>(
            () => InsertFiguresAsync(subject.PersonId, gross, net));

        Assert.Equal(CheckViolation, SqlStateOf(refusal));
    }

    [Fact]
    public async Task Correcting_the_latest_row_keeps_its_created_at()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await InsertFiguresAsync(subject.PersonId, 1_000m, 800m);

        var before = await LatestAsync(subject.PersonId);

        await database.ModifyAsServiceRole(
            context => context.Economies
                .Where(row => row.Id == before.Id)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(row => row.GrossIncomeMonthly, 1_100m)
                        .SetProperty(row => row.NetIncomeMonthly, 900m),
                    Cancellation),
            Cancellation);

        var after = await LatestAsync(subject.PersonId);

        Assert.Equal(before.Id, after.Id);
        Assert.Equal(before.CreatedAt, after.CreatedAt);
        Assert.Equal(1_100m, after.GrossIncomeMonthly);
        Assert.Equal(900m, after.NetIncomeMonthly);
    }

    [Fact]
    public async Task Rewriting_created_at_on_the_latest_row_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await InsertFiguresAsync(subject.PersonId, 0, 0);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => database.ModifyAsServiceRole(
                context => context.Economies
                    .Where(row => row.PersonId == subject.PersonId)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(row => row.CreatedAt, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        Cancellation),
                Cancellation));

        Assert.Equal(CheckViolation, refusal.SqlState);
    }

    [Fact]
    public async Task Updating_an_older_economy_row_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await InsertFiguresAsync(subject.PersonId, 0m, 0m);
        await InsertFiguresAsync(subject.PersonId, 1_000m, 800m);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => database.ModifyAsServiceRole(
                context => context.Economies
                    .Where(row => row.PersonId == subject.PersonId && row.GrossIncomeMonthly == 0m)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(row => row.GrossIncomeMonthly, 1m),
                        Cancellation),
                Cancellation));

        Assert.Equal(CheckViolation, refusal.SqlState);
    }

    [Fact]
    public async Task Deleting_an_economy_row_without_the_person_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await InsertFiguresAsync(subject.PersonId, 0, 0);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => database.ModifyAsServiceRole(
                context => context.Economies
                    .Where(row => row.PersonId == subject.PersonId)
                    .ExecuteDeleteAsync(Cancellation),
                Cancellation));

        Assert.Equal(CheckViolation, refusal.SqlState);
    }

    [Fact]
    public async Task Deleting_a_person_takes_their_economy_rows()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        await database.ModifyAsServiceRole(
            async context =>
            {
                var member = await context.People
                    .SingleAsync(row => row.Id == subject.HouseholdMemberPersonId, Cancellation);
                context.People.Remove(member);
            },
            Cancellation);

        var remaining = await database.QueryAsServiceRole(services => services.Context().Economies
            .CountAsync(row => row.PersonId == subject.HouseholdMemberPersonId, Cancellation));

        Assert.Equal(0, remaining);
    }

    [Fact]
    public async Task Reclassifying_an_adult_as_a_child_is_refused()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => database.ModifyAsServiceRole(
                context => context.People
                    .Where(row => row.Id == subject.PersonId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.IsChild, true), Cancellation),
                Cancellation));

        Assert.Equal(CheckViolation, refusal.SqlState);

        var remaining = await database.QueryAsServiceRole(services => services.Context().Economies
            .CountAsync(row => row.PersonId == subject.PersonId, Cancellation));

        Assert.Equal(0, remaining);
    }

    [Fact]
    public async Task Two_inserts_in_one_transaction_do_not_share_a_created_at()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        await database.AddAsServiceRole(
            db =>
            {
                db.Economies.Add(new Economy { PersonId = subject.PersonId, GrossIncomeMonthly = 1, NetIncomeMonthly = 1 });
                db.Economies.Add(new Economy { PersonId = subject.PersonId, GrossIncomeMonthly = 2, NetIncomeMonthly = 2 });
            },
            Cancellation);

        var stamps = await database.QueryAsServiceRole(services => services.Context().Economies
            .Where(row => row.PersonId == subject.PersonId && row.GrossIncomeMonthly > 0)
            .Select(row => row.CreatedAt)
            .ToListAsync(Cancellation));

        Assert.Equal(2, stamps.Distinct().Count());
    }

    private Task InsertPeopleAsync(Guid householdId, bool isChild, int count) =>
        database.AddAsServiceRole(
            db =>
            {
                for (var i = 0; i < count; i++)
                {
                    db.People.Add(new Person { Id = Guid.NewGuid(), HouseholdId = householdId, IsChild = isChild });
                }
            },
            Cancellation);

    private Task<EconomyStamp> LatestAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().Economies
            .Where(row => row.PersonId == personId)
            .OrderByDescending(row => row.CreatedAt)
            .ThenByDescending(row => row.Id)
            .Select(row => new EconomyStamp(row.Id, row.CreatedAt, row.GrossIncomeMonthly, row.NetIncomeMonthly))
            .FirstAsync(Cancellation));

    private Task InsertFiguresAsync(Guid personId, decimal gross, decimal net) =>
        database.AddAsServiceRole(
            db => db.Economies.Add(new Economy
            {
                PersonId = personId,
                GrossIncomeMonthly = gross,
                NetIncomeMonthly = net,
            }),
            Cancellation);

    private static string SqlStateOf(DbUpdateException refusal) =>
        Assert.IsType<PostgresException>(refusal.InnerException).SqlState;

    private sealed record EconomyStamp(Guid Id, DateTime CreatedAt, decimal GrossIncomeMonthly, decimal NetIncomeMonthly);
}
