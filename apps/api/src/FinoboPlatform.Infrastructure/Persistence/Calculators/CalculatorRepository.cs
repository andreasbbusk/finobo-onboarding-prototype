using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Calculators;

// Caught outside the scope: the failed transaction must roll back before the failure is judged.

/// <summary>
/// What a calculator run reads and writes: the person read in the caller's scope, and the atomic persist
/// as the backend. See <c>docs/api/modules/calculators.md</c>.
/// </summary>
internal sealed partial class CalculatorRepository(
    PlatformScopeFactory scopes,
    IPersonDirectory people,
    CalculatorRpc calculators,
    ILogger<CalculatorRepository> logger) : ICalculatorRepository
{
    /// <summary>The caller's person id, read in the caller's own scope.</summary>
    /// <returns>The id, or <c>null</c> where the caller has no person row.</returns>
    /// <exception cref="InternalErrorException">The lookup failed in the database.</exception>
    public Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        scopes.RunAsUserAsync(
            authUserId,
            _ => people.FindPersonIdAsync(authUserId, cancellationToken),
            cancellationToken);

    /// <summary>Writes one run, its audit and its figures, and never throws for a database refusal.</summary>
    /// <returns>The written outcome, or one carrying the refusal.</returns>
    /// <exception cref="InvalidOperationException">The run carries loan ids, but not one per loan.</exception>
    public async Task<CalculatorRunOutcome> PersistRunAsync(
        Guid personId,
        string calculatorKey,
        CalculatedRun run,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);

        // Built before the scope opens, so a malformed run is refused without a transaction.
        var write = CalculatorRows.Write(run);

        try
        {
            await scopes.RunAsBackendAsync(
                    _ => calculators.CreateCalculatorRun(personId, calculatorKey, write, cancellationToken),
                    cancellationToken);

            return CalculatorRunOutcome.Written;
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            var (sqlState, message, hint) = DbFailure.Log(failure, LogPersistRefused);

            return new CalculatorRunOutcome(new CalculatorRunFailure(sqlState, message, hint));
        }
    }

    // Named "errorCode": the Sentry scrubber drops an exact "code" key, and DbFailure already keeps
    // Postgres's `detail` out of dbMessage.
    [LoggerMessage(
        EventId = 38,
        Level = LogLevel.Error,
        Message = "Calculator: persist failed; returning unpersisted result {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogPersistRefused(string? errorCode, string dbMessage, string? hint);
}
