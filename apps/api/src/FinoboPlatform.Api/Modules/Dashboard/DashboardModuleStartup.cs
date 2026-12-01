using FinoboPlatform.Core.Modules.Dashboard;
using FinoboPlatform.Core.Modules.Dashboard.Interfaces;
using FinoboPlatform.Core.Modules.Loans.Interfaces;

namespace FinoboPlatform.Api.Modules.Dashboard;

/// <summary>Registers what the dashboard endpoint resolves.</summary>
internal static class DashboardModuleStartup
{
    /// <summary>Registers the dashboard service.</summary>
    internal static void AddDashboardModule(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // A factory: ValidateOnBuild would demand IDashboardRepository and ILoanRepository, which exist
        // only with a connection string. See docs/api/reference/cross-cutting.md.
        builder.Services.AddScoped(scope => new DashboardService(
            scope.GetRequiredService<IDashboardRepository>(),
            scope.GetRequiredService<ILoanRepository>()));
    }
}
