using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Stands in for the registration rows of <c>platform.auth_flow</c>: one flow, found only for an accepted kind.</summary>
internal sealed class ScriptedSignUpFlowRepository : ISignUpFlowRepository
{
    private readonly List<string> _calls = [];

    /// <summary>Every call it received, named by the port method, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>The flow it holds, if any.</summary>
    internal PendingSignUp? Flow { get; set; }

    /// <summary>The name the flow's person row holds, which a lookup reads alongside the flow.</summary>
    internal AccountName? PersonName { get; set; } = new("Ada", "Lovelace");

    /// <summary>Whether a person row exists to hang a flow on.</summary>
    internal bool HasPerson { get; set; } = true;

    /// <summary>The last name the last start wrote with its flow, if any.</summary>
    internal string? LastName { get; private set; }

    /// <summary>What <see cref="ConsumeAsync"/> throws instead of answering, or null.</summary>
    internal Exception? ConsumeFailure { get; set; }

    /// <inheritdoc/>
    public Task<bool> StartAsync(PendingSignUp flow, CancellationToken cancellationToken)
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
    public Task<bool> StartWithLastNameAsync(PendingSignUp signUp, string lastName, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(StartWithLastNameAsync));

        if (!HasPerson)
        {
            return Task.FromResult(false);
        }

        LastName = lastName;
        Flow = signUp;

        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Task<PendingSignUp?> FindAsync(
        Guid flowId,
        IReadOnlyCollection<SignUpFlowKind> kinds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kinds);

        _calls.Add(nameof(FindAsync));

        return Task.FromResult(
            Flow is { } flow && flow.Id == flowId && kinds.Contains(flow.Kind)
                ? flow with { Name = PersonName }
                : null);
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
    public Task<PendingSignUp?> ChargeAsync(
        Guid flowId,
        IReadOnlyCollection<SignUpFlowKind> kinds,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kinds);

        _calls.Add(nameof(ChargeAsync));

        if (Flow is not { } flow || flow.Id != flowId || !kinds.Contains(flow.Kind)
            || flow.Attempts >= maxAttempts || flow.ExpiresAt <= now)
        {
            return Task.FromResult<PendingSignUp?>(null);
        }

        Flow = flow with { Attempts = flow.Attempts + 1 };

        return Task.FromResult<PendingSignUp?>(Flow with { Name = PersonName });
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

        if (ConsumeFailure is not null)
        {
            return Task.FromException(ConsumeFailure);
        }

        if (Flow is { } flow && flow.Id == flowId)
        {
            Flow = null;
        }

        return Task.CompletedTask;
    }
}
