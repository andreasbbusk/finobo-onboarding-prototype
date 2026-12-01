using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary>
/// <c>platform.save_onboarding_goals</c> replaces the goal set, never with nothing. Cases compare the
/// stored kinds, since a count passes an appending function too, and the non-empty guard is paired
/// with the goals surviving, because the function deletes before it inserts.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OnboardingGoalReplaceTests(PlatformDatabaseFixture database)
{
    private const string TwoGoals = """[{"kind":"renovation"},{"kind":"other","free_text":"Ny carport"}]""";

    private const string OneNewGoal = """[{"kind":"move"}]""";

    private const string NoGoals = "[]";

    private static readonly string[] TwoGoalKinds = ["other", "renovation"];

    private static readonly string[] OneNewGoalKind = ["move"];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_second_submit_replaces_the_whole_goal_set()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await SaveGoals(person, TwoGoals);
        var afterFirst = await GoalKindsOf(person);

        await SaveGoals(person, OneNewGoal);
        var afterSecond = await GoalKindsOf(person);

        Assert.Equal(TwoGoalKinds, afterFirst);
        Assert.Equal(OneNewGoalKind, afterSecond);
    }

    [Fact]
    public async Task An_empty_submit_is_refused_and_leaves_the_goal_set_intact()
    {
        var person = await database.NewPersonAsync(Cancellation);

        await SaveGoals(person, TwoGoals);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => SaveGoals(person, NoGoals));
        var survivors = await GoalKindsOf(person);

        Assert.Equal("22023", refusal.SqlState);
        Assert.Equal("p_goals must be a non-empty jsonb array", refusal.MessageText);
        Assert.Equal(TwoGoalKinds, survivors);
    }

    private Task SaveGoals(PlatformPerson person, string goalsJson) =>
        database.RunAsServiceRole(services => services.GetRequiredService<OnboardingRpc>()
            .SaveOnboardingGoals(person.PersonId, goalsJson, Cancellation));

    /// <summary>
    /// The person's stored goal kinds, sorted in C# rather than by the database: these are
    /// collated strings, and the container's locale is not the assertion's subject.
    /// </summary>
    private async Task<IReadOnlyList<string>> GoalKindsOf(PlatformPerson person)
    {
        var kinds = await database.QueryAsServiceRole(async services => await services.Context().Goals
            .AsNoTracking()
            .Where(row => row.PersonId == person.PersonId)
            .Select(row => row.Kind)
            .ToListAsync(Cancellation));

        return [.. kinds.Order(StringComparer.Ordinal)];
    }
}
