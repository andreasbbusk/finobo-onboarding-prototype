using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Modules.Auth.Interfaces;

/// <summary>The two email-change kinds of <c>platform.auth_flow</c>, each call in its own privileged scope, as the table has no <c>authenticated</c> grant.</summary>
public interface IEmailChangeFlowRepository
{
    /// <summary>Replaces whatever open change the account has, at either stage, with <paramref name="pendingChange"/> at the current-address stage.</summary>
    /// <returns><see langword="false"/> where the account has no person row.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<bool> StartAsync(Guid authUserId, PendingContactChange pendingChange, CancellationToken cancellationToken);

    /// <summary>Charges one attempt to present a code, in the same statement that checks the flow still has one.</summary>
    /// <param name="stage">Only a flow at this stage is charged.</param>
    /// <returns>The account's own change as charged; <see langword="null"/> where none is open at that stage, unexpired and under the cap.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<PendingContactChange?> ChargeAsync(
        Guid authUserId,
        Guid flowId,
        EmailChangeStage stage,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken);

    /// <summary>Moves a current-address flow to the new-address stage with <paramref name="pendingChange"/>'s digest, attempts and expiry.</summary>
    /// <returns><see langword="false"/> where the flow is no longer at the current-address stage.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<bool> AdvanceAsync(PendingContactChange pendingChange, CancellationToken cancellationToken);

    /// <summary>Gives back one charged attempt, never taking the count below zero.</summary>
    /// <param name="stage">Only a flow still at this stage is refunded.</param>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task RefundAsync(Guid flowId, EmailChangeStage stage, CancellationToken cancellationToken);

    /// <summary>Spends the flow and every other open change of its person, so none of their codes can be reused.</summary>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task ConsumeAsync(Guid flowId, CancellationToken cancellationToken);
}
