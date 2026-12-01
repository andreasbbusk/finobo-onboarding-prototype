using FinoboPlatform.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>The attempt counter on <c>platform.auth_flow</c>, changed only in the statement that checks it.</summary>
internal static class AuthFlowAttempts
{
    // Postgres re-checks the predicate on the row it waited to lock, so guesses in flight
    // together cannot all pass one read of the count.
    /// <summary>Charges one attempt to the rows still unexpired and under <paramref name="maxAttempts"/>.</summary>
    /// <returns>How many rows were charged: one, or none where the flow is spent.</returns>
    internal static Task<int> ChargeAsync(
        this IQueryable<AuthFlow> rows,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        var instant = now.UtcDateTime;

        return rows
            .Where(flow => flow.Attempts < maxAttempts && flow.ExpiresAt > instant)
            .ExecuteUpdateAsync(
                set => set.SetProperty(flow => flow.Attempts, flow => flow.Attempts + 1),
                cancellationToken);
    }

    /// <summary>Gives back one attempt, never below zero.</summary>
    internal static Task<int> RefundAsync(
        this IQueryable<AuthFlow> rows,
        Guid flowId,
        CancellationToken cancellationToken) =>
        rows
            .Where(flow => flow.Id == flowId && flow.Attempts > 0)
            .ExecuteUpdateAsync(
                set => set.SetProperty(flow => flow.Attempts, flow => flow.Attempts - 1),
                cancellationToken);
}
