using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Recall;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Onboarding;

/// <summary>
/// Reads a person's own onboarding figures and goals back — the one onboarding call that runs in
/// the caller's own scope. See <c>docs/api/modules/onboarding.md</c>.
/// </summary>
internal sealed partial class OnboardingRecallRepository(
    PlatformScopeFactory scopes,
    IPersonDirectory people,
    ILogger<OnboardingRecallRepository> logger) : IOnboardingRecallRepository
{
    /// <summary>The figures of the caller's newest onboarding run, and the kinds of their goals.</summary>
    /// <returns>The recall, or <c>null</c> where the caller has no person row.</returns>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    public Task<OnboardingRecall?> FindRecallAsync(Guid authUserId, CancellationToken cancellationToken) =>
        scopes.RunAsUserAsync(
            authUserId,
            database => RecalledAsync(database, authUserId, cancellationToken),
            LogRecallFailed,
            OnboardingMessages.RecallFailed,
            cancellationToken);

    private async Task<OnboardingRecall?> RecalledAsync(
        PlatformDbContext database,
        Guid authUserId,
        CancellationToken cancellationToken)
    {
        var personId = await people.FindPersonIdAsync(authUserId, cancellationToken);

        return personId is null
            ? null
            : new OnboardingRecall(
                await NewestFiguresOfAsync(database, personId.Value, cancellationToken),
                await GoalKindsOfAsync(database, personId.Value, cancellationToken));
    }

    private static async Task<IReadOnlyList<GoalKind>> GoalKindsOfAsync(
        PlatformDbContext database,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var kinds = await database.Goals
            .Where(goal => goal.DeletedAt == null && goal.PersonId == personId)
            .Select(goal => goal.Kind)
            .ToListAsync(cancellationToken);

        return [.. kinds.Select(GoalKinds.Parse).Order()];
    }

    // create_calculator_run writes a run and its figures together, so the newest figures are the newest run's.
    private static async Task<RefinancingFigures?> NewestFiguresOfAsync(
        PlatformDbContext database,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var newest = await database.CalculatorResultRefinancings
            .AsNoTracking()
            .Where(row => row.Run.PersonId == personId && row.Run.CalculatorKey == CalculatorKeys.Onboarding)
            .OrderByDescending(row => row.Run.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return newest is null ? null : FiguresOf(newest);
    }

    /// <summary>The figures a stored refinancing row holds.</summary>
    internal static RefinancingFigures FiguresOf(CalculatorResultRefinancing row) =>
        new()
        {
            CurrentMonthlyPayment = row.CurrentMonthlyPayment,
            NewMonthlyPayment = row.NewMonthlyPayment,
            MonthlySavings = row.MonthlySavings,
            YearlySavings = row.YearlySavings,
            DebtReduction = row.DebtReduction,
            FreeEquity = row.FreeEquity,
            LoanToValue = row.LoanToValue,
        };

    // Named "errorCode": the Sentry scrubber drops an exact "code" key, the spelling OTP codes use.
    [LoggerMessage(
        EventId = 35,
        Level = LogLevel.Error,
        Message = "Onboarding: failed to fetch the onboarding result {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogRecallFailed(string? errorCode, string dbMessage, string? hint);
}
