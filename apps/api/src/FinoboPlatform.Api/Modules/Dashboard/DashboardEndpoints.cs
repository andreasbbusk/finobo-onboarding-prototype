using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Modules.Dashboard.Responses;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Dashboard;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FinoboPlatform.Api.Modules.Dashboard;

/// <summary>
/// The dashboard module's HTTP surface: one read, the landing page's figures. See
/// <c>docs/api/modules/dashboard.md</c>.
/// </summary>
internal static class DashboardEndpoints
{
    /// <summary>Maps <c>GET /dashboard</c>.</summary>
    internal static void MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(DashboardRoutes.Dashboard, GetDashboardAsync)
            .WithName(DashboardRoutes.GetDashboardOperation)
            .WithTags(DashboardRoutes.Tag)
            .RequireAuth();
    }

    // No parameters, because the subject is the account behind the bearer token: there
    // is nothing a caller could ask for that is not already decided by who they are.
    private static async Task<Ok<GetDashboardResponse>> GetDashboardAsync(
        IAuthContext auth,
        DashboardService dashboard,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auth);
        ArgumentNullException.ThrowIfNull(dashboard);

        var snapshot = await dashboard
            .GetDashboardAsync(CallerId.Of(auth), cancellationToken);

        return TypedResults.Ok(GetDashboardResponse.From(snapshot));
    }
}
