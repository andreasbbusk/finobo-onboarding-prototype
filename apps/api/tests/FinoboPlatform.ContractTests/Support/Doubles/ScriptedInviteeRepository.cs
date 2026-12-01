using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Invites.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the live-invite read on <c>platform.household_invite</c>: one token, one invitee.</summary>
internal sealed class ScriptedInviteeRepository(string? liveToken, Invitee? invitee) : IInviteeRepository
{
    /// <summary>No live invite. Any token is unknown, and confirm may link.</summary>
    internal ScriptedInviteeRepository()
        : this(null, null)
    {
    }

    /// <summary>The person the live token names; <see langword="null"/> is a dead token.</summary>
    internal Invitee? Invitee { get; set; } = invitee;

    /// <inheritdoc/>
    public Task<Invitee?> FindLiveInviteeAsync(string rawToken, CancellationToken cancellationToken) =>
        Task.FromResult(string.Equals(rawToken, liveToken, StringComparison.Ordinal) ? Invitee : null);

    /// <inheritdoc/>
    public Task<bool> MayLinkSignupAsync(Guid personId, CancellationToken cancellationToken) =>
        Task.FromResult(true);
}
