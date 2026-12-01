namespace FinoboPlatform.Core.Modules.Loans.Interfaces;

/// <summary>
/// The caller's own loans, behind a port <c>Core</c> owns. It runs as the signed-in caller
/// rather than as the backend, so the <c>select own</c> policies make the answer safe.
/// </summary>
public interface ILoanRepository
{
    /// <summary>
    /// The caller's live loans, oldest first. No privileged twin: a caller without a session has just
    /// submitted its loans and needs no read.
    /// </summary>
    /// <returns>Their loans, empty where they hold none and where they have no person row.</returns>
    /// <exception cref="Errors.InternalErrorException">The read was refused — deliberately not "no loans".</exception>
    Task<IReadOnlyList<Loan>> ListForCallerAsync(Guid authUserId, CancellationToken cancellationToken);
}
