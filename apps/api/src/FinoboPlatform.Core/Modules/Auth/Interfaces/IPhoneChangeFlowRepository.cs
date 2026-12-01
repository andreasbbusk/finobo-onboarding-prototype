using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Modules.Auth.Interfaces;

/// <summary>The <c>phone_change</c> kind of <c>platform.auth_flow</c>, each call in its own privileged scope, as the table has no <c>authenticated</c> grant.</summary>
public interface IPhoneChangeFlowRepository
{
    /// <summary>Replaces the account's open phone change with <paramref name="pendingChange"/>.</summary>
    /// <returns><see langword="false"/> where the account has no person row.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<bool> StartAsync(Guid authUserId, PendingContactChange pendingChange, CancellationToken cancellationToken);

    /// <summary>Charges one attempt to present a code, in the same statement that checks the flow still has one.</summary>
    /// <returns>The account's own change as charged; <see langword="null"/> where none is open, unexpired and under the cap.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<PendingContactChange?> ChargeAsync(
        Guid authUserId,
        Guid flowId,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken);

    /// <summary>Gives back one charged attempt, never taking the count below zero.</summary>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task RefundAsync(Guid flowId, CancellationToken cancellationToken);

    /// <summary>Spends the account's own flow and moves the account onto its number, confirmed, in one transaction.</summary>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<PhoneChangeConfirmation> ConfirmAsync(Guid authUserId, PendingContactChange pendingChange, CancellationToken cancellationToken);
}
