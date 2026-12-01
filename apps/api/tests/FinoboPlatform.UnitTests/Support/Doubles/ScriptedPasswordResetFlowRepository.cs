using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Stands in for the <c>password_reset</c> rows of <c>platform.auth_flow</c>, holding at most one flow.</summary>
internal sealed class ScriptedPasswordResetFlowRepository : IPasswordResetFlowRepository
{
    private readonly List<string> _calls = [];

    /// <summary>Every call it received, named by the port method, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>The flow it holds, if any.</summary>
    internal PendingPasswordReset? Flow { get; set; }

    /// <summary>Whether a person row exists to hang a flow on.</summary>
    internal bool HasPerson { get; set; } = true;

    /// <inheritdoc/>
    public Task<bool> StartAsync(PendingPasswordReset flow, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(StartAsync));

        if (!HasPerson)
        {
            return Task.FromResult(false);
        }

        Flow = flow;

        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Task CarryForwardAsync(Guid flowId, string continuationToken, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(CarryForwardAsync));

        if (Flow is { } flow && flow.Id == flowId)
        {
            Flow = flow with { ContinuationToken = continuationToken };
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<PendingPasswordReset?> ChargeAsync(
        Guid flowId,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        _calls.Add(nameof(ChargeAsync));

        if (Flow is not { } flow || flow.Id != flowId || flow.Attempts >= maxAttempts || flow.ExpiresAt <= now)
        {
            return Task.FromResult<PendingPasswordReset?>(null);
        }

        Flow = flow with { Attempts = flow.Attempts + 1 };

        return Task.FromResult<PendingPasswordReset?>(Flow);
    }

    /// <inheritdoc/>
    public Task RefundAsync(Guid flowId, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(RefundAsync));

        if (Flow is { Attempts: > 0 } flow && flow.Id == flowId)
        {
            Flow = flow with { Attempts = flow.Attempts - 1 };
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task ConsumeAsync(Guid flowId, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(ConsumeAsync));

        if (Flow is { } flow && flow.Id == flowId)
        {
            Flow = null;
        }

        return Task.CompletedTask;
    }
}
