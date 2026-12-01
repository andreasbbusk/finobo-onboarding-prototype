using System.Globalization;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Recall;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary>
/// The recall read behind <c>GET /onboarding/result</c>: the join that picks the run, the goal kinds, and
/// the policies that decide whose runs are visible. <see cref="Cannot_reach_a_stranger_run_the_predicate_points_at"/>
/// is the one test that fails if the scope becomes privileged.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OnboardingRecallRepositoryTests(PlatformDatabaseFixture database)
{
    /// <summary>The figures the seeded run shows.</summary>
    private static readonly RefinancingFigures SeededFigures = new()
    {
        CurrentMonthlyPayment = 7_200,
        NewMonthlyPayment = 5_200,
        MonthlySavings = 2_000,
        YearlySavings = 24_000,
        DebtReduction = 0,
        FreeEquity = 1_950_000,
        LoanToValue = 0.371m,
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // The figures come from the run's own calculator_result_refinancing row.
    [Fact]
    public async Task Serves_the_figures_its_run_stored()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var recalled = await RecalledAsync(subject.Person.AuthUserId);

        Assert.Equal(SeededFigures, recalled?.Figures);
    }

    [Fact]
    public async Task Serves_the_newest_runs_figures()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await NewerRunSavingAsync(subject.PersonId, 3_900);

        var recalled = await RecalledAsync(subject.Person.AuthUserId);

        Assert.Equal(3_900m, recalled?.Figures?.MonthlySavings);
    }

    // Saved in reverse: rows saved together share created_at, so only the recall's own sort gives kind order.
    [Fact]
    public async Task Serves_every_goal_kind_the_schema_takes_in_kind_order()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var kinds = Enum.GetValues<GoalKind>();
        await SaveGoalsAsync(
            person.PersonId,
            [.. kinds.OrderDescending().Select(kind => new OnboardingGoal(kind, kind == GoalKind.Other ? "Ny carport" : null))]);

        var recalled = await RecalledAsync(person.AuthUserId);

        Assert.Equal(kinds, recalled?.Goals);
    }

    [Fact]
    public async Task Answers_nothing_for_a_caller_with_no_person_row()
    {
        var recalled = await RecalledAsync(Guid.NewGuid());

        Assert.Null(recalled);
    }

    [Fact]
    public async Task Reads_only_the_callers_own_runs()
    {
        var subjects = await database.NewSubjectsAsync(2, Cancellation);
        await NewerRunSavingAsync(subjects[1].PersonId, 3_900);

        var owner = await RecalledAsync(subjects[0].Person.AuthUserId);
        var stranger = await RecalledAsync(subjects[1].Person.AuthUserId);

        Assert.Equal(SeededFigures.MonthlySavings, owner?.Figures?.MonthlySavings);
        Assert.Equal(3_900m, stranger?.Figures?.MonthlySavings);
    }

    [Fact]
    public async Task Cannot_reach_a_stranger_run_the_predicate_points_at()
    {
        var subjects = await database.NewSubjectsAsync(2, Cancellation);
        var caller = subjects[0];
        var stranger = subjects[1];

        var own = await MisdirectedRecallAsync(caller.Person.AuthUserId, caller.PersonId);
        var reached = await MisdirectedRecallAsync(caller.Person.AuthUserId, stranger.PersonId);

        Assert.Equal(SeededFigures, own?.Figures);

        Assert.NotNull(reached);
        Assert.Null(reached.Figures);
    }

    /// <summary>A newer onboarding run of the person's, whose figures save <paramref name="monthlySavings"/> a month.</summary>
    private Task<Guid> NewerRunSavingAsync(Guid personId, decimal monthlySavings) =>
        database.QueryAsServiceRole(services => services.GetRequiredService<CalculatorRpc>().CreateCalculatorRun(
            personId,
            CalculatorKeys.Onboarding,
            CalculatorRunFixtures.Run with
            {
                RefinancingJson = CalculatorRunFixtures.FiguresJson.Replace(
                    "\"monthly_savings\":2000",
                    string.Create(CultureInfo.InvariantCulture, $"\"monthly_savings\":{monthlySavings}"),
                    StringComparison.Ordinal),
            },
            Cancellation));

    private async Task SaveGoalsAsync(Guid personId, IReadOnlyList<OnboardingGoal> goals)
    {
        await using var services = database.Scope();

        await services.ServiceProvider
            .GetRequiredService<IOnboardingRepository>()
            .SaveGoalsAsync(personId, goals, Cancellation);
    }

    /// <summary>
    /// Outside any RLS scope, because the store opens its own: a caller already holding one
    /// would be asking EF for a second transaction on the same context.
    /// </summary>
    private async Task<OnboardingRecall?> RecalledAsync(Guid authUserId)
    {
        await using var services = database.Scope();

        return await services.ServiceProvider
            .GetRequiredService<IOnboardingRecallRepository>()
            .FindRecallAsync(authUserId, Cancellation);
    }

    /// <summary>
    /// <see cref="RecalledAsync"/> with the person lookup replaced, so the store filters on
    /// <paramref name="personId"/> in <paramref name="authUserId"/>'s scope. Its own container, still as
    /// <c>finobo_app</c>, because the substitution has to precede construction.
    /// </summary>
    private async Task<OnboardingRecall?> MisdirectedRecallAsync(Guid authUserId, Guid personId)
    {
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddPlatformPersistence(database.ApplicationConnectionString, ScopeTripwire.Disarmed)
            .AddScoped<IPersonDirectory>(_ => new FixedPersonDirectory(personId))
            .BuildServiceProvider();
        await using var services = provider.CreateAsyncScope();

        return await services.ServiceProvider
            .GetRequiredService<IOnboardingRecallRepository>()
            .FindRecallAsync(authUserId, Cancellation);
    }

    /// <summary>Names one person, whoever asks and whatever scope it is asked in.</summary>
    private sealed class FixedPersonDirectory(Guid personId) : IPersonDirectory
    {
        public Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken) =>
            Task.FromResult<Guid?>(personId);
    }
}
