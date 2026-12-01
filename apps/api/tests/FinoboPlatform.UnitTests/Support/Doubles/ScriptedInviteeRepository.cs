using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Invites.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Stands in for the invite read a signup confirm asks before it links the account.</summary>
internal sealed class ScriptedInviteeRepository : IInviteeRepository
{
    /// <summary>What <see cref="MayLinkSignupAsync"/> answers. True is a plain signup, or an invite that is still live.</summary>
    internal bool MayLink { get; set; } = true;

    /// <inheritdoc/>
    public Task<Invitee?> FindLiveInviteeAsync(string rawToken, CancellationToken cancellationToken) =>
        Task.FromResult<Invitee?>(null);

    /// <inheritdoc/>
    public Task<bool> MayLinkSignupAsync(Guid personId, CancellationToken cancellationToken) =>
        Task.FromResult(MayLink);
}
