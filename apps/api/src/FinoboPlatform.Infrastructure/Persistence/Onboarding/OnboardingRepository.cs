using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Onboarding;

// Every refusal is caught outside the scope: a raised exception aborts its transaction,
// so the scope has to be disposed — and therefore rolled back — before anything decides
// what the failure means.

/// <summary>The onboarding case writes, each in its own <c>service_role</c> scope. See <c>docs/api/modules/onboarding.md</c>.</summary>
internal sealed partial class OnboardingRepository(
    PlatformScopeFactory scopes,
    OnboardingRpc onboarding,
    ILogger<OnboardingRepository> logger) : IOnboardingRepository
{
    /// <summary>The step names the failure log line carries.</summary>
    private const string PropertyStep = "property";
    private const string GoalsStep = "goals";
    private const string LoansStep = "loans";
    private const string UnclaimedCasesStep = "unclaimed case purge";

    /// <inheritdoc/>
    public async Task<int> DeleteUnclaimedCasesAsync(DateTimeOffset claimExpiredBefore, CancellationToken cancellationToken)
    {
        try
        {
            return await scopes.RunAsBackendAsync(
                    database => UnregisteredPersonDeletes.DeleteUnclaimedCasesAsync(
                        database,
                        claimExpiredBefore.UtcDateTime,
                        cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(UnclaimedCasesStep, failure, InternalErrorException.DefaultMessage);
        }
    }

    /// <summary>Creates the onboarding property, its person link and its initial valuation.</summary>
    /// <returns>The property id.</returns>
    /// <exception cref="InternalErrorException">The write was refused.</exception>
    public async Task<Guid> StartSessionAsync(
        Guid personId,
        EnrichedProperty enriched,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(enriched);

        try
        {
            return await scopes.RunAsBackendAsync(
                    _ => onboarding.StartOnboardingSession(
                        personId,
                        OnboardingRows.Property(enriched),
                        enriched.EstimatedValue,
                        ValueSourceOf(enriched),
                        cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(PropertyStep, failure, OnboardingMessages.CaseWriteFailed);
        }
    }

    /// <summary>Replaces the person's goal set.</summary>
    /// <exception cref="InternalErrorException">The write was refused.</exception>
    public async Task SaveGoalsAsync(
        Guid personId,
        IReadOnlyList<OnboardingGoal> goals,
        CancellationToken cancellationToken)
    {
        try
        {
            await scopes.RunAsBackendAsync(
                    _ => onboarding.SaveOnboardingGoals(personId, OnboardingRows.Goals(goals), cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(GoalsStep, failure, OnboardingMessages.CaseWriteFailed);
        }
    }

    /// <summary>Replaces the person's loan set and its links to the property.</summary>
    /// <exception cref="InternalErrorException">The write was refused.</exception>
    public async Task SaveLoansAsync(
        Guid personId,
        Guid propertyId,
        IReadOnlyList<OnboardingLoan> loans,
        CancellationToken cancellationToken)
    {
        try
        {
            await scopes.RunAsBackendAsync(
                    _ => onboarding.SaveOnboardingLoans(
                        personId,
                        OnboardingRows.Loans(loans),
                        propertyId,
                        cancellationToken),
                    cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw Failed(LoansStep, failure, OnboardingMessages.CaseWriteFailed);
        }
    }

    // Null for an estimate with no known source too, which the function refuses: the request
    // validation has already turned that body away, so reaching it here is a defect.
    private static string? ValueSourceOf(EnrichedProperty enriched) =>
        ValueSources.Of(enriched)?.WireValue();

    // No person id: the calculation step's person id is the bearer key to its case, and log text reaches Sentry unscrubbed.
    /// <summary>The 500 a refused write ends in: the SQLSTATE to the log, the message to the client.</summary>
    private InternalErrorException Failed(string step, Exception failure, string message) =>
        DbFailure.Failed(
            failure,
            (errorCode, dbMessage, hint) => LogWriteFailed(step, errorCode, dbMessage, hint),
            message);

    // ErrorCode rather than Code: the Sentry scrubber filters an exact `code` key,
    // because that is the spelling an OTP code arrives under.
    [LoggerMessage(
        EventId = 34,
        Level = LogLevel.Error,
        Message = "Onboarding: an onboarding write was refused {Step} {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogWriteFailed(
        string step,
        string? errorCode,
        string dbMessage,
        string? hint);
}
