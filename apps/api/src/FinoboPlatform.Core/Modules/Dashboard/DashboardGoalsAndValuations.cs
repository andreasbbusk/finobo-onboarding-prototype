namespace FinoboPlatform.Core.Modules.Dashboard;

/// <summary>
/// The caller's goal and valuation rows as read, empty rather than null for a person who recorded
/// nothing. Their loans come through <c>ILoanRepository</c>.
/// </summary>
/// <param name="Goals">Their goals, oldest first.</param>
/// <param name="Valuations">Their property valuations, oldest first.</param>
public sealed record DashboardGoalsAndValuations(
    IReadOnlyList<DashboardGoalSummary> Goals,
    IReadOnlyList<PropertyValuation> Valuations);
