using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Dashboard;
using FinoboPlatform.Core.Modules.Dashboard.Interfaces;
using FinoboPlatform.Core.Modules.Loans.Interfaces;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Dashboard;

/// <summary>
/// The dashboard's two queries against real Postgres. Their <c>where</c> clauses repeat the policies,
/// so <see cref="Cannot_reach_a_stranger_the_predicate_points_at"/> tells the two apart. See
/// <c>docs/api/modules/dashboard.md</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class DashboardRepositoryTests(PlatformDatabaseFixture database)
{
    /// <summary>What the seeded subject owes on its two loans.</summary>
    private const decimal MortgageDebt = 1_250_000m;

    private const decimal BankDebt = 300_000m;

    /// <summary>What the seeded subject's property was valued at during onboarding.</summary>
    private const decimal SeededValuation = 3_100_000m;

    /// <summary>Postgres's refusal of a table the current role may not read.</summary>
    private const string InsufficientPrivilege = "42501";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Answers_the_callers_loans_goals_and_valuations_with_the_figures_they_support()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var snapshot = await SnapshotOfAsync(subject.AuthUserId);

        Assert.Equal(subject.LoanIds.Order(), snapshot.Loans.Select(loan => loan.Id).Order());
        Assert.Equal(subject.GoalId, Assert.Single(snapshot.GoalsAndValuations.Goals).Id);
        Assert.Equal(SeededValuation, Assert.Single(snapshot.GoalsAndValuations.Valuations).Value);
        Assert.Equal(
            new DashboardStatistics(
                MortgageDebt + BankDebt,
                ((MortgageDebt * 3.5m) + (BankDebt * 6.0m)) / (MortgageDebt + BankDebt),
                SeededValuation,
                (MortgageDebt + BankDebt) / SeededValuation),
            snapshot.Statistics);
    }

    [Fact]
    public async Task Reads_the_whole_valuation_log_oldest_first_and_takes_the_newest_as_the_figure()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await database.AddValuationAsync(subject.PropertyId, 3_300_000, "public_valuation", DateTime.UtcNow.AddDays(1), Cancellation);
        await database.AddValuationAsync(subject.PropertyId, 2_500_000, "user_input", DateTime.UtcNow.AddYears(-1), Cancellation);

        var snapshot = await SnapshotOfAsync(subject.AuthUserId);

        Assert.Equal(
            [(2_500_000m, "user_input"), (SeededValuation, "avm"), (3_300_000m, "public_valuation")],
            snapshot.GoalsAndValuations.Valuations.Select(
                valuation => (valuation.Value, valuation.Source)));
        Assert.Equal(3_300_000m, snapshot.Statistics.PropertyValue);
    }

    [Fact]
    public async Task Breaks_a_valuation_timestamp_tie_by_id_for_the_series_and_figure()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var recordedAt = DateTime.UtcNow.AddDays(1);
        var lowerId = Guid.Parse("10000000-0000-0000-0000-000000000000");
        var higherId = Guid.Parse("20000000-0000-0000-0000-000000000000");

        await database.AddValuationAsync(subject.PropertyId, 3_300_000, "public_valuation", recordedAt, Cancellation, higherId);
        await database.AddValuationAsync(subject.PropertyId, 2_500_000, "user_input", recordedAt, Cancellation, lowerId);

        var snapshot = await SnapshotOfAsync(subject.AuthUserId);

        Assert.Equal([2_500_000m, 3_300_000m], snapshot.GoalsAndValuations.Valuations.TakeLast(2).Select(row => row.Value));
        Assert.Equal(3_300_000m, snapshot.Statistics.PropertyValue);
    }

    [Fact]
    public async Task Reads_goals_oldest_first()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var olderGoal = await AddGoalAsync(subject.PersonId, DateTime.UtcNow.AddYears(-1));
        var goalsAndValuations = await GoalsAndValuationsOfAsync(subject.AuthUserId);

        Assert.Equal([olderGoal, subject.GoalId], goalsAndValuations!.Goals.Select(goal => goal.Id));
    }

    [Fact]
    public async Task A_soft_deleted_goal_drops_out()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var before = await GoalsAndValuationsOfAsync(subject.AuthUserId);
        await SoftDeleteGoalAsync(subject.GoalId);
        var after = await GoalsAndValuationsOfAsync(subject.AuthUserId);

        Assert.Single(before!.Goals);
        Assert.Empty(after!.Goals);
    }

    [Fact]
    public async Task Reads_only_the_callers_own_goals()
    {
        var subjects = await database.NewSubjectsAsync(2, Cancellation);

        var owner = await GoalsAndValuationsOfAsync(subjects[0].AuthUserId);

        Assert.Equal(subjects[0].GoalId, Assert.Single(owner!.Goals).Id);
        Assert.DoesNotContain(subjects[1].GoalId, owner.Goals.Select(goal => goal.Id));
    }

    [Fact]
    public async Task Cannot_reach_a_stranger_the_predicate_points_at()
    {
        var subjects = await database.NewSubjectsAsync(2, Cancellation);
        var caller = subjects[0];
        var stranger = subjects[1];

        var own = await MisdirectedReadAsync(caller.AuthUserId, caller.PersonId);
        var reached = await MisdirectedReadAsync(caller.AuthUserId, stranger.PersonId);

        Assert.Single(own!.Goals);
        Assert.Single(own.Valuations);

        Assert.NotNull(reached);
        Assert.Empty(reached.Goals);
        Assert.Empty(reached.Valuations);
    }

    [Fact]
    public async Task A_person_with_nothing_recorded_reads_as_empty_rather_than_as_missing()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var goalsAndValuations = await GoalsAndValuationsOfAsync(person.AuthUserId);

        Assert.NotNull(goalsAndValuations);
        Assert.Empty(goalsAndValuations.Goals);
        Assert.Empty(goalsAndValuations.Valuations);
    }

    [Fact]
    public async Task A_caller_with_no_person_row_reads_as_nothing()
    {
        Assert.Null(await GoalsAndValuationsOfAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task A_refused_read_raises_rather_than_reading_as_no_person()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var before = await GoalsAndValuationsOfAsync(subject.AuthUserId);

        var failure = await database.WithoutSelectAsync(
            "platform.person",
            "authenticated",
            () => Assert.ThrowsAsync<InternalErrorException>(() => GoalsAndValuationsOfAsync(subject.AuthUserId)));

        Assert.Single(before!.Goals);
        // The lookup is PersonDirectory's, which classifies a refused person read
        // itself; Dashboard's own wrap still covers the two row queries.
        Assert.Equal(AuthMessages.PersonLookupFailed, failure.Message);
        Assert.Equal(InsufficientPrivilege, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
        Assert.Single((await GoalsAndValuationsOfAsync(subject.AuthUserId))!.Goals);
    }

    /// <summary>
    /// Outside any RLS scope, because the repository opens its own: a caller already holding
    /// one would be asking EF for a second transaction on the same context.
    /// </summary>
    private async Task<DashboardGoalsAndValuations?> GoalsAndValuationsOfAsync(Guid authUserId)
    {
        await using var services = database.Scope();

        return await services.ServiceProvider
            .GetRequiredService<IDashboardRepository>()
            .FindGoalsAndValuationsAsync(authUserId, Cancellation);
    }

    /// <summary>
    /// The same read through the service, so the figures are the product's and the loans come
    /// from the loan repository's own scope rather than from this one.
    /// </summary>
    private async Task<DashboardSnapshot> SnapshotOfAsync(Guid authUserId)
    {
        await using var services = database.Scope();

        return await new DashboardService(
                services.ServiceProvider.GetRequiredService<IDashboardRepository>(),
                services.ServiceProvider.GetRequiredService<ILoanRepository>())
            .GetDashboardAsync(authUserId, Cancellation);
    }

    /// <summary>
    /// <see cref="GoalsAndValuationsOfAsync"/> with the person lookup replaced, so the query filters on
    /// <paramref name="personId"/> in <paramref name="authUserId"/>'s scope. Its own container, still as
    /// <c>finobo_app</c>, because the substitution has to precede construction.
    /// </summary>
    private async Task<DashboardGoalsAndValuations?> MisdirectedReadAsync(Guid authUserId, Guid personId)
    {
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddPlatformPersistence(database.ApplicationConnectionString, ScopeTripwire.Disarmed)
            .AddScoped<IPersonDirectory>(_ => new FixedPersonDirectory(personId))
            .BuildServiceProvider();
        await using var services = provider.CreateAsyncScope();

        return await services.ServiceProvider
            .GetRequiredService<IDashboardRepository>()
            .FindGoalsAndValuationsAsync(authUserId, Cancellation);
    }

    /// <summary>
    /// A second goal through EF, because <c>save_onboarding_goals</c> replaces the set and stamps
    /// <c>now()</c>; <c>move</c> is allowed by <c>goal_kind_chk</c> and is not the seeded kind.
    /// </summary>
    private async Task<Guid> AddGoalAsync(Guid personId, DateTime createdAt)
    {
        var goal = new Goal { PersonId = personId, Kind = "move", CreatedAt = createdAt };
        await database.AddAsServiceRole(context => context.Goals.Add(goal), Cancellation);

        return goal.Id;
    }

    private Task SoftDeleteGoalAsync(Guid goalId) =>
        database.ModifyAsServiceRole(
            async context => (await context.Goals.SingleAsync(goal => goal.Id == goalId, Cancellation))
                .DeletedAt = DateTime.UtcNow,
            Cancellation);

    /// <summary>Names one person, whoever asks and whatever scope it is asked in.</summary>
    private sealed class FixedPersonDirectory(Guid personId) : IPersonDirectory
    {
        public Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken) =>
            Task.FromResult<Guid?>(personId);
    }
}
