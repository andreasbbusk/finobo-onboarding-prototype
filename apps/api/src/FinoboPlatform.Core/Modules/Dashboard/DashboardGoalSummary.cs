namespace FinoboPlatform.Core.Modules.Dashboard;

/// <summary>One of the caller's goals, as onboarding recorded it.</summary>
/// <param name="Kind">One of the values <c>goal_kind_chk</c> allows.</param>
public sealed record DashboardGoalSummary(Guid Id, string Kind);
