using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Dashboard.Interfaces;
using FinoboPlatform.Core.Modules.Loans.Interfaces;

namespace FinoboPlatform.Core.Modules.Dashboard;

/// <summary>The dashboard's application service: the caller's own rows and the figures they support.</summary>
public sealed class DashboardService(
    IDashboardRepository dashboardRepository,
    ILoanRepository loanRepository)
{
    /// <summary>The caller's dashboard.</summary>
    /// <exception cref="NotFoundException">
    /// The caller has no <c>platform.person</c> row. One who has one and has recorded nothing
    /// gets empty collections and null figures instead.
    /// </exception>
    public async Task<DashboardSnapshot> GetDashboardAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        // Before the loans, so a caller with no person row is the 404 that sends them back to
        // onboarding rather than a snapshot over the empty list the loan repository answers with.
        var goalsAndValuations = await dashboardRepository
            .FindGoalsAndValuationsAsync(authUserId, cancellationToken)
            ?? throw new NotFoundException(AuthMessages.PersonNotFound);

        // A second caller-scope transaction: a Core port cannot join a scope another
        // repository has already opened and closed.
        var loans = await loanRepository.ListForCallerAsync(authUserId, cancellationToken);

        return DashboardSnapshot.Of(loans, goalsAndValuations);
    }
}
