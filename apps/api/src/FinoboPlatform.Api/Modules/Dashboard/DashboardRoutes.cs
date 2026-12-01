namespace FinoboPlatform.Api.Modules.Dashboard;

/// <summary>
/// The path, the tag and the operation id this module publishes. The operation id names
/// the client's route constant: <c>getDashboard</c> becomes <c>GET_DASHBOARD_ROUTE</c>.
/// </summary>
internal static class DashboardRoutes
{
    /// <summary>The caller's dashboard.</summary>
    internal const string Dashboard = "/dashboard";

    /// <summary>The OpenAPI tag every route here carries.</summary>
    internal const string Tag = "dashboard";

    /// <summary>Operation id for <c>GET /dashboard</c>.</summary>
    internal const string GetDashboardOperation = "getDashboard";
}
