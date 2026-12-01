using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Auth.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the <c>phone_change</c> rows of <c>platform.auth_flow</c>, holding at most one flow as the real store does.</summary>
internal sealed class ScriptedPhoneChangeFlowRepository : IPhoneChangeFlowRepository
{
    private readonly List<(Guid AuthUserId, string Phone)> _writtenPhones = [];

    /// <summary>The pending change it holds, if any.</summary>
    internal PendingContactChange? PendingChange { get; set; }

    /// <summary>The account the held flow belongs to.</summary>
    internal Guid Owner { get; set; }

    /// <summary>Whether the account has a person row.</summary>
    internal bool HasPerson { get; set; } = true;

    /// <summary>Whether the confirming write fails in the database.</summary>
    internal bool ConfirmFails { get; set; }

    /// <summary>Whether the confirm finds the flow already spent, as a restart or a concurrent confirm would leave it.</summary>
    internal bool LosesFlow { get; set; }

    /// <summary>The numbers written onto person rows, by account, in order.</summary>
    internal IReadOnlyList<(Guid AuthUserId, string Phone)> WrittenPhones => _writtenPhones;

    /// <inheritdoc/>
    public Task<bool> StartAsync(Guid authUserId, PendingContactChange pendingChange, CancellationToken cancellationToken)
    {
        if (HasPerson)
        {
            PendingChange = pendingChange;
            Owner = authUserId;
        }

        return Task.FromResult(HasPerson);
    }

    /// <inheritdoc/>
    public Task<PendingContactChange?> ChargeAsync(
        Guid authUserId,
        Guid flowId,
        DateTimeOffset now,
        int maxAttempts,
        CancellationToken cancellationToken)
    {
        if (PendingChange is not { } pendingChange || pendingChange.Id != flowId || Owner != authUserId
            || pendingChange.Attempts >= maxAttempts || pendingChange.ExpiresAt <= now)
        {
            return Task.FromResult<PendingContactChange?>(null);
        }

        PendingChange = pendingChange with { Attempts = pendingChange.Attempts + 1 };

        return Task.FromResult<PendingContactChange?>(PendingChange);
    }

    /// <inheritdoc/>
    public Task RefundAsync(Guid flowId, CancellationToken cancellationToken)
    {
        if (PendingChange is { Attempts: > 0 } pendingChange && pendingChange.Id == flowId)
        {
            PendingChange = pendingChange with { Attempts = pendingChange.Attempts - 1 };
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<PhoneChangeConfirmation> ConfirmAsync(
        Guid authUserId,
        PendingContactChange pendingChange,
        CancellationToken cancellationToken)
    {
        if (ConfirmFails)
        {
            throw new InternalErrorException(AuthModuleMessages.PhoneChangeStoreFailed);
        }

        if (LosesFlow)
        {
            return Task.FromResult(PhoneChangeConfirmation.FlowGone);
        }

        if (!HasPerson)
        {
            return Task.FromResult(PhoneChangeConfirmation.NoPerson);
        }

        _writtenPhones.Add((authUserId, pendingChange.NewValue));
        PendingChange = null;

        return Task.FromResult(PhoneChangeConfirmation.Written);
    }
}
