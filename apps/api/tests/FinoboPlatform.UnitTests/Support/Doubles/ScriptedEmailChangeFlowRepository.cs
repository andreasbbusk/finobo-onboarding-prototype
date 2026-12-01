using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Stands in for <c>platform.auth_flow</c>, holding at most one flow as the real store does.</summary>
internal sealed class ScriptedEmailChangeFlowRepository : IEmailChangeFlowRepository
{
    private readonly List<string> _calls = [];

    /// <summary>The port methods called, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    /// <summary>The pending change it holds, if any.</summary>
    internal PendingContactChange? PendingChange { get; set; }

    /// <summary>The account the held flow belongs to.</summary>
    internal Guid Owner { get; set; }

    /// <summary>The stage the held flow is at.</summary>
    internal EmailChangeStage Stage { get; set; }

    /// <summary>Whether the next advance finds the flow moved on, as a concurrent confirm would leave it.</summary>
    internal bool LosesAdvance { get; set; }

    /// <summary>Whether the account has a person row.</summary>
    internal bool HasPerson { get; set; } = true;

    /// <inheritdoc/>
    public Task<bool> StartAsync(Guid authUserId, PendingContactChange pendingChange, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(StartAsync));

        if (!HasPerson)
        {
            return Task.FromResult(false);
        }

        PendingChange = pendingChange;
        Owner = authUserId;
        Stage = EmailChangeStage.CurrentAddress;

        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Task<PendingContactChange?> ChargeAsync(
        Guid authUserId,
        Guid flowId,
        EmailChangeStage stage,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        _calls.Add(nameof(ChargeAsync));

        if (PendingChange is not { } pendingChange || pendingChange.Id != flowId || Owner != authUserId || Stage != stage
            || pendingChange.Attempts >= maxAttempts || pendingChange.ExpiresAt <= now)
        {
            return Task.FromResult<PendingContactChange?>(null);
        }

        PendingChange = pendingChange with { Attempts = pendingChange.Attempts + 1 };

        return Task.FromResult<PendingContactChange?>(PendingChange);
    }

    /// <inheritdoc/>
    public Task<bool> AdvanceAsync(PendingContactChange pendingChange, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(AdvanceAsync));

        if (LosesAdvance || PendingChange?.Id != pendingChange.Id || Stage != EmailChangeStage.CurrentAddress)
        {
            return Task.FromResult(false);
        }

        PendingChange = pendingChange;
        Stage = EmailChangeStage.NewAddress;

        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Task RefundAsync(Guid flowId, EmailChangeStage stage, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(RefundAsync));

        if (PendingChange is { Attempts: > 0 } pendingChange && pendingChange.Id == flowId && Stage == stage)
        {
            PendingChange = pendingChange with { Attempts = pendingChange.Attempts - 1 };
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task ConsumeAsync(Guid flowId, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(ConsumeAsync));

        if (PendingChange is { } pendingChange && pendingChange.Id == flowId)
        {
            PendingChange = null;
        }

        return Task.CompletedTask;
    }
}
