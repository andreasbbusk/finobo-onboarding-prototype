using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Core.Modules.Dashboard;

/// <summary>What <c>GET /dashboard</c> answers: the caller's rows and the figures they support.</summary>
/// <param name="Statistics">The four headline figures.</param>
/// <param name="Loans">Their live loans, oldest first, as the loan repository answered them.</param>
/// <param name="GoalsAndValuations">Their goals and their property valuations.</param>
public sealed record DashboardSnapshot(
    DashboardStatistics Statistics,
    IReadOnlyList<Loan> Loans,
    DashboardGoalsAndValuations GoalsAndValuations)
{
    /// <summary>
    /// The snapshot <paramref name="loans"/> and <paramref name="goalsAndValuations"/> produce.
    /// </summary>
    public static DashboardSnapshot Of(
        IReadOnlyList<Loan> loans,
        DashboardGoalsAndValuations goalsAndValuations)
    {
        ArgumentNullException.ThrowIfNull(goalsAndValuations);

        return new DashboardSnapshot(
            DashboardStatistics.Of(loans, goalsAndValuations.Valuations),
            loans,
            goalsAndValuations);
    }
}
