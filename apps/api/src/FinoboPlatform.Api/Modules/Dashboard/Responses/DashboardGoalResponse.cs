using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Dashboard;

namespace FinoboPlatform.Api.Modules.Dashboard.Responses;

/// <summary>One of the caller's goals. The free-text note they may have written is not published.</summary>
/// <param name="Id">The goal's id, stable across reads, for keying a list on.</param>
/// <param name="Kind">What the goal is about, as onboarding recorded it.</param>
public sealed record DashboardGoalResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("kind")] string Kind)
{
    /// <summary>The published shape of a core goal summary.</summary>
    internal static DashboardGoalResponse From(DashboardGoalSummary goal)
    {
        ArgumentNullException.ThrowIfNull(goal);

        return new DashboardGoalResponse(goal.Id, goal.Kind);
    }
}
