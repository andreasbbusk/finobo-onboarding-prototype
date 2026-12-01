namespace FinoboPlatform.Core.Invites.Interfaces;

/// <summary>
/// One invite lifecycle, behind a port <c>Core</c> owns so no endpoint depends on which
/// module issues invites. <typeparamref name="TDraft"/> is the issuer's own payload
/// shape — household's is <c>HouseholdInvite</c> — so a second invite brings its
/// own type rather than extending this one with flags.
/// </summary>
public interface IInvite<TDraft>
{
    /// <summary>Issues a new invite from <paramref name="invite"/>, replacing any live one.</summary>
    Task CreateAsync(Guid actorAuthUserId, TDraft invite, CancellationToken cancellationToken);

    /// <summary>Revokes the caller's live invite, if any.</summary>
    Task RevokeAsync(Guid actorAuthUserId, CancellationToken cancellationToken);

    /// <summary>Accepts the invite <paramref name="rawToken"/> identifies.</summary>
    Task AcceptAsync(Guid actorAuthUserId, string rawToken, CancellationToken cancellationToken);

    /// <summary>
    /// Finds a live invite from its raw token for the landing page: login vs signup.
    /// </summary>
    Task<InviteLanding> FindLandingAsync(string rawToken, CancellationToken cancellationToken);
}
