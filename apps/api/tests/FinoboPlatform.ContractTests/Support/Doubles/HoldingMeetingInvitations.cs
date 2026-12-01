using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>The invitations port, which tells a test it was handed an invitation and holds each send until the test lets it finish.</summary>
internal sealed class HoldingMeetingInvitations : IMeetingInvitations
{
    private readonly TaskCompletionSource _invited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes once an invitation is handed over.</summary>
    internal Task Invited => _invited.Task;

    /// <summary>What each send waits for.</summary>
    internal required Task Send { get; init; }

    /// <inheritdoc/>
    public Task InviteAsync(CustomerInvitation invitation)
    {
        _invited.TrySetResult();

        return Send;
    }
}
