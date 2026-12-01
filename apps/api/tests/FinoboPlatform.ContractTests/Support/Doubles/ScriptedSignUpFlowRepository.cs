using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the registration rows of <c>platform.auth_flow</c>: one flow, found only for an accepted kind.</summary>
internal sealed class ScriptedSignUpFlowRepository : ISignUpFlowRepository
{
    /// <summary>The flow it holds, if any.</summary>
    internal PendingSignUp? Flow { get; set; }

    /// <summary>Whether a person row exists to hang a flow on.</summary>
    internal bool HasPerson { get; set; } = true;

    /// <summary>The last name the last start wrote with its flow, if any.</summary>
    internal string? LastName { get; private set; }

    /// <inheritdoc/>
    public Task<bool> StartAsync(PendingSignUp flow, CancellationToken cancellationToken)
    {
        if (!HasPerson)
        {
            return Task.FromResult(false);
        }

        Flow = flow;

        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public async Task<bool> StartWithLastNameAsync(PendingSignUp signUp, string lastName, CancellationToken cancellationToken)
    {
        if (!await StartAsync(signUp, cancellationToken))
        {
            return false;
        }

        LastName = lastName;

        return true;
    }

    /// <inheritdoc/>
    public Task<PendingSignUp?> FindAsync(
        Guid flowId,
        IReadOnlyCollection<SignUpFlowKind> kinds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kinds);

        return Task.FromResult(
            Flow is { } flow && flow.Id == flowId && kinds.Contains(flow.Kind) ? flow : null);
    }

    /// <inheritdoc/>
    public Task CarryForwardAsync(Guid flowId, string continuationToken, CancellationToken cancellationToken)
    {
        if (Flow is { } flow && flow.Id == flowId)
        {
            Flow = flow with { ContinuationToken = continuationToken };
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<PendingSignUp?> ChargeAsync(
        Guid flowId,
        IReadOnlyCollection<SignUpFlowKind> kinds,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kinds);

        if (Flow is not { } flow || flow.Id != flowId || !kinds.Contains(flow.Kind)
            || flow.Attempts >= maxAttempts || flow.ExpiresAt <= now)
        {
            return Task.FromResult<PendingSignUp?>(null);
        }

        Flow = flow with { Attempts = flow.Attempts + 1 };

        return Task.FromResult<PendingSignUp?>(Flow);
    }

    /// <inheritdoc/>
    public Task RefundAsync(Guid flowId, CancellationToken cancellationToken)
    {
        if (Flow is { Attempts: > 0 } flow && flow.Id == flowId)
        {
            Flow = flow with { Attempts = flow.Attempts - 1 };
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task ConsumeAsync(Guid flowId, CancellationToken cancellationToken)
    {
        if (Flow is { } flow && flow.Id == flowId)
        {
            Flow = null;
        }

        return Task.CompletedTask;
    }
}
