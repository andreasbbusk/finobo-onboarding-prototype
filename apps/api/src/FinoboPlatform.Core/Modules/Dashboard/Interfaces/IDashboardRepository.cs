namespace FinoboPlatform.Core.Modules.Dashboard.Interfaces;

/// <summary>
/// The caller's goals and property valuations. It runs as the signed-in caller, so the
/// <c>select own</c> policies make the answer safe. Their loans come from <c>ILoanRepository</c>.
/// </summary>
public interface IDashboardRepository
{
    /// <summary>The caller's goals and property valuations.</summary>
    /// <returns><see langword="null"/> only where they have an account but no person row.</returns>
    Task<DashboardGoalsAndValuations?> FindGoalsAndValuationsAsync(
        Guid authUserId,
        CancellationToken cancellationToken);
}
