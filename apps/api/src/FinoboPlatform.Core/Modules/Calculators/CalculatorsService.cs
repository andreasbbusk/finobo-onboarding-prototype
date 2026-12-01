using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>
/// One refinancing calculator run: settle whose run it is, calculate through the Director, persist.
/// The failure paths are asymmetric; see <c>docs/api/modules/calculators.md</c>.
/// </summary>
public sealed class CalculatorsService(
    IRefinancingDirector director,
    ICalculatorRepository calculatorRepository,
    IIssueReporter issues) : ICalculatorRunner
{
    /// <inheritdoc/>
    public async Task<RefinancingCalculatorRun> RunForCallerAsync(
        Guid authUserId,
        RefinancingRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Before the calculation, so a caller with no person row is the 404 that sends them back to onboarding
        // without spending a market request first.
        var personId = await RequirePersonIdAsync(authUserId, cancellationToken);
        var calculated = (await director.CalculateAsync(request, cancellationToken)).RequireCalculated();

        // The loans were sent rather than stored, so there is no loan row to attribute a result to.
        var run = CalculatedRun.Of(loanIds: [], calculated);

        return await PersistAsync(personId, CalculatorKeys.Refinancing, run, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<RefinancingCalculatorRun?> RunForPersonAsync(
        Guid personId,
        CalculatorProperty calculatorProperty,
        IReadOnlyList<OnboardingLoan> loans,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(calculatorProperty);
        ArgumentNullException.ThrowIfNull(loans);

        var request = new RefinancingRequest(calculatorProperty, [.. loans.Select(StatedLoan.From)]);
        if (await director.CalculateAsync(request, cancellationToken) is not RefinancingOutcome.Calculated calculated)
        {
            return null;
        }

        return await StoreForPersonAsync(personId, loans, calculated, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<RefinancingCalculatorRun> StoreForPersonAsync(
        Guid personId,
        IReadOnlyList<OnboardingLoan> loans,
        RefinancingOutcome.Calculated calculation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(loans);

        var run = CalculatedRun.Of([.. loans.Select(loan => loan.Id)], calculation);

        return PersistAsync(personId, CalculatorKeys.Onboarding, run, cancellationToken);
    }

    /// <summary>Stores the run under the key and tells the caller its figures, loan counts and whether it was stored.</summary>
    private async Task<RefinancingCalculatorRun> PersistAsync(
        Guid personId,
        string calculatorKey,
        CalculatedRun run,
        CancellationToken cancellationToken)
    {
        var outcome = await calculatorRepository.PersistRunAsync(personId, calculatorKey, run, cancellationToken);

        return new RefinancingCalculatorRun(run.Figures, LoanCounts.Of(run.Calculation.Result), Stored(outcome));
    }

    private async Task<Guid> RequirePersonIdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        await calculatorRepository.FindPersonIdAsync(authUserId, cancellationToken)
        ?? throw new NotFoundException(AuthMessages.PersonNotFound);

    /// <summary>Reports a refused persist and answers whether the run was stored.</summary>
    private bool Stored(CalculatorRunOutcome outcome)
    {
        if (outcome.IsPersisted)
        {
            return true;
        }

        issues.CaptureError(
            CalculatorMessages.PersistFailed,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                // Named "errorCode": the Sentry scrubber drops an exact "code" key, the spelling OTP codes use.
                ["errorCode"] = outcome.Failure.ErrorCode,
                ["dbMessage"] = outcome.Failure.Message,
                ["hint"] = outcome.Failure.Hint,
            });

        return false;
    }
}
