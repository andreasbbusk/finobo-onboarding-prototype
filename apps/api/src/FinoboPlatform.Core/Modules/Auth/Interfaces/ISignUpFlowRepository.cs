using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Core.Modules.Auth.Interfaces;

/// <summary>The registration rows of <c>platform.auth_flow</c>, each call in its own privileged scope, as the table has no <c>authenticated</c> grant.</summary>
public interface ISignUpFlowRepository
{
    /// <summary>Replaces the person's open registration of that kind with <paramref name="flow"/>.</summary>
    /// <returns><see langword="false"/> where no such person row exists.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<bool> StartAsync(PendingSignUp flow, CancellationToken cancellationToken);

    /// <summary>As <see cref="StartAsync"/>, and writes <paramref name="lastName"/> on the person in the same transaction.</summary>
    /// <returns><see langword="false"/> where no such person row exists.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<bool> StartWithLastNameAsync(PendingSignUp signUp, string lastName, CancellationToken cancellationToken);

    /// <summary>The open registration carrying <paramref name="flowId"/>, of one of <paramref name="kinds"/>.</summary>
    /// <returns><see langword="null"/> where no row of those kinds carries that id.</returns>
    /// <exception cref="InternalErrorException">The read failed in the database.</exception>
    Task<PendingSignUp?> FindAsync(
        Guid flowId,
        IReadOnlyCollection<SignUpFlowKind> kinds,
        CancellationToken cancellationToken);

    /// <summary>Replaces the provider's handle on the flow, which every answer supersedes.</summary>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task CarryForwardAsync(Guid flowId, string continuationToken, CancellationToken cancellationToken);

    /// <summary>Charges one attempt to present a code, in the same statement that checks the flow still has one.</summary>
    /// <returns>The flow as charged; <see langword="null"/> where none of those kinds is open, unexpired and under the cap.</returns>
    /// <exception cref="InternalErrorException">The write failed in the database.</exception>
    Task<PendingSignUp?> ChargeAsync(
        Guid flowId,
        IReadOnlyCollection<SignUpFlowKind> kinds,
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
