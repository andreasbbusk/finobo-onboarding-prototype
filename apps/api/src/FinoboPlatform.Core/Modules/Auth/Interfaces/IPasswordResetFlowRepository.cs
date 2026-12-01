using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Modules.Auth.Interfaces;

/// <summary>The <c>password_reset</c> rows of <c>platform.auth_flow</c>, each call in its own privileged scope, as the table has no <c>authenticated</c> grant.</summary>
public interface IPasswordResetFlowRepository
{
    /// <summary>Replaces whatever open reset the person has with <paramref name="flow"/>.</summary>
    /// <returns><see langword="false"/> where no such person row exists.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<bool> StartAsync(PendingPasswordReset flow, CancellationToken cancellationToken);

    /// <summary>Replaces the provider's handle on the flow, which every answer supersedes.</summary>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task CarryForwardAsync(Guid flowId, string continuationToken, CancellationToken cancellationToken);

    /// <summary>Charges one attempt to present a code, in the same statement that checks the flow still has one.</summary>
    /// <returns>The flow as charged; <see langword="null"/> where no reset is open, unexpired and under the cap.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<PendingPasswordReset?> ChargeAsync(
        Guid flowId,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken);

    /// <summary>Gives back one charged attempt, never taking the count below zero.</summary>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task RefundAsync(Guid flowId, CancellationToken cancellationToken);

    /// <summary>Spends the flow, so its code cannot be presented a second time.</summary>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task ConsumeAsync(Guid flowId, CancellationToken cancellationToken);
}
