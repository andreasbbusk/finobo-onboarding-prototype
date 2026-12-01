using FinoboPlatform.Core.Modules.Dashboard;
using FinoboPlatform.Core.Modules.Dashboard.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Stands in for the dashboard's goal and valuation read. It scripts the 500 outcome;
/// <c>DashboardRepositoryTests</c> proves a real <c>42501</c> produces it.
/// </summary>
internal sealed class ScriptedDashboardRepository : IDashboardRepository
{
    /// <summary>
    /// The goal and the two valuations the stored fixture holds — what the integration
    /// harness seeds, so the arithmetic on the wire is checkable by hand.
    /// </summary>
    internal static readonly DashboardGoalsAndValuations Stored = new(
        [
            new DashboardGoalSummary(Guid.Parse("9a4d2f61-7c58-4b0e-8d13-6f2a5b8c4d07"), GoalKinds.Renovation),
        ],
        [
            new PropertyValuation(
                Guid.Parse("171f9c39-c258-4a04-a2d6-ae99e4d004ac"),
                new DateTime(2026, 6, 15, 9, 0, 0, DateTimeKind.Utc),
                3_000_000,
                "avm"),
            new PropertyValuation(
                Guid.Parse("d1797894-1813-47f7-9d75-0f39ae9fe073"),
                new DateTime(2026, 8, 15, 9, 0, 0, DateTimeKind.Utc),
                3_100_000,
                "avm"),
        ]);

    /// <summary>What a person with an account and nothing recorded yet owns.</summary>
    internal static readonly DashboardGoalsAndValuations Nothing = new([], []);

    /// <summary>What the read answers. Null is the caller with no person row.</summary>
    internal DashboardGoalsAndValuations? GoalsAndValuations { get; set; } = Stored;

    /// <summary>Set to make the read fail instead of answering.</summary>
    internal Exception? Failure { get; set; }

    public Task<DashboardGoalsAndValuations?> FindGoalsAndValuationsAsync(
        Guid authUserId,
        CancellationToken cancellationToken) =>
        Failure is null
            ? Task.FromResult(GoalsAndValuations)
            : Task.FromException<DashboardGoalsAndValuations?>(Failure);
}
