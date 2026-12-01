using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Dashboard;

namespace FinoboPlatform.Api.Modules.Dashboard.Responses;

/// <summary>
/// The caller's dashboard. A caller who has recorded nothing gets this shape with three
/// empty arrays and four null figures — a well-formed answer, not a 404.
/// </summary>
/// <param name="Stats">The four headline figures.</param>
/// <param name="Loans">Their live loans, oldest first.</param>
/// <param name="Goals">Their goals, oldest first.</param>
/// <param name="Valuations">Their property valuation log, oldest first.</param>
public sealed record GetDashboardResponse(
    [property: JsonPropertyName("stats")] DashboardStatsResponse Stats,
    [property: JsonPropertyName("loans")] IReadOnlyList<DashboardLoanResponse> Loans,
    [property: JsonPropertyName("goals")] IReadOnlyList<DashboardGoalResponse> Goals,
    [property: JsonPropertyName("valuations")] IReadOnlyList<PropertyValuationResponse> Valuations)
{
    /// <summary>The published shape of a core dashboard snapshot.</summary>
    internal static GetDashboardResponse From(DashboardSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return new GetDashboardResponse(
            DashboardStatsResponse.From(snapshot.Statistics),
            [.. snapshot.Loans.Select(DashboardLoanResponse.From)],
            [.. snapshot.GoalsAndValuations.Goals.Select(DashboardGoalResponse.From)],
            [.. snapshot.GoalsAndValuations.Valuations.Select(PropertyValuationResponse.From)]);
    }
}
