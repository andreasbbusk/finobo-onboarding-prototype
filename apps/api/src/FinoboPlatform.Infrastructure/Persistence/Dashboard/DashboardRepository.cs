using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Dashboard;
using FinoboPlatform.Core.Modules.Dashboard.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Dashboard;

/// <summary>
/// Reads the caller's goals and property valuations, in the caller's own scope.
/// See <c>docs/api/modules/dashboard.md</c>.
/// </summary>
internal sealed partial class DashboardRepository(
    PlatformScopeFactory scopes,
    IPersonDirectory people,
    ILogger<DashboardRepository> logger) : IDashboardRepository
{
    /// <summary>The caller's goals and property valuations.</summary>
    /// <returns>The rows, or <c>null</c> where the caller has no person row.</returns>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    public Task<DashboardGoalsAndValuations?> FindGoalsAndValuationsAsync(
        Guid authUserId,
        CancellationToken cancellationToken) =>
        scopes.RunAsUserAsync(
            authUserId,
            database => ReadAsync(database, authUserId, cancellationToken),
            LogReadFailed,
            DashboardMessages.ReadFailed,
            cancellationToken);

    private async Task<DashboardGoalsAndValuations?> ReadAsync(
        PlatformDbContext database,
        Guid authUserId,
        CancellationToken cancellationToken)
    {
        var personId = await people.FindPersonIdAsync(authUserId, cancellationToken);

        return personId is null
            ? null
            : await GoalsAndValuationsOfAsync(database, personId.Value, cancellationToken);
    }

    private static async Task<DashboardGoalsAndValuations> GoalsAndValuationsOfAsync(
        PlatformDbContext database,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var goals = await GoalsOfAsync(database, personId, cancellationToken);
        var valuations = await ValuationsOfAsync(database, personId, cancellationToken);

        return new DashboardGoalsAndValuations(goals, valuations);
    }

    /// <summary>The person's goals, soft-deleted ones excluded, oldest first.</summary>
    private static async Task<IReadOnlyList<DashboardGoalSummary>> GoalsOfAsync(
        PlatformDbContext database,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var goals = await database.Goals
            .AsNoTracking()
            .Where(goal => goal.DeletedAt == null && goal.PersonId == personId)
            .OrderBy(goal => goal.CreatedAt)
            .ThenBy(goal => goal.Id)
            .Select(goal => new DashboardGoalSummary(goal.Id, goal.Kind))
            .ToListAsync(cancellationToken);

        return goals;
    }

    /// <summary>
    /// Every valuation of every live property the person is linked to, oldest first — the whole
    /// append log, because the log is the trend series.
    /// </summary>
    private static async Task<IReadOnlyList<PropertyValuation>> ValuationsOfAsync(
        PlatformDbContext database,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var valuations = await database.PropertyValues
            .AsNoTracking()
            .OfLivePropertiesOf(personId)
            .OrderBy(valuation => valuation.CreatedAt)
            .ThenBy(valuation => valuation.Id)
            .Select(valuation => new PropertyValuation(
                valuation.Id,
                valuation.CreatedAt,
                valuation.Value,
                valuation.Source))
            .ToListAsync(cancellationToken);

        return valuations;
    }

    // Named "errorCode": the Sentry scrubber drops an exact "code" key, and DbFailure already keeps
    // Postgres's `detail` out of dbMessage.
    [LoggerMessage(
        EventId = 39,
        Level = LogLevel.Error,
        Message = "Dashboard: failed to read the caller's goals and valuations {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogReadFailed(string? errorCode, string dbMessage, string? hint);
}
