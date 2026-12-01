namespace FinoboPlatform.Core.Modules.Dashboard;

/// <summary>
/// What the dashboard's failures reach the client and the operator with. Public because the
/// read raises its failure in <c>Infrastructure</c>, the only layer that can read a SQLSTATE.
/// </summary>
public static class DashboardMessages
{
    /// <summary>
    /// 500 from a read the database refused, with the SQLSTATE logged and none of it on the
    /// wire. Deliberately not the funnel's 404 — see <c>docs/api/modules/dashboard.md</c>.
    /// </summary>
    public const string ReadFailed = "Failed to fetch dashboard data";
}
