namespace FinoboPlatform.Core.Modules.Calculators.Interfaces;

/// <summary>
/// The calculator module's run repository. The adapter opens every scope, and the read throws
/// where the write reports; see <c>docs/api/modules/calculators.md</c>.
/// </summary>
public interface ICalculatorRepository
{
    /// <summary>
    /// The person id for a signed-in caller. Runs in the <em>caller's</em> scope, so the
    /// <c>person: select own</c> policy restricts the visible rows rather than the predicate.
    /// </summary>
    /// <returns><see langword="null"/> where the caller has no person row.</returns>
    /// <exception cref="Errors.InternalErrorException">The read was refused — deliberately not "no row".</exception>
    Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken);

    /// <summary>Writes the run, its audit and its figures in one transaction.</summary>
    /// <returns><see cref="CalculatorRunOutcome.Written"/>, or a refusal — it never throws for one.</returns>
    Task<CalculatorRunOutcome> PersistRunAsync(
        Guid personId,
        string calculatorKey,
        CalculatedRun run,
        CancellationToken cancellationToken);
}
