namespace FinoboPlatform.Core.Invites.Interfaces;

/// <summary>Reads who a live invite names, so a signup can start on that person and confirm can refuse a dead one.</summary>
public interface IInviteeRepository
{
    /// <summary>The person the live invite for <paramref name="rawToken"/> names.</summary>
    /// <returns><see langword="null"/> where no live invite has that token: unknown, expired, revoked or accepted.</returns>
    /// <exception cref="Errors.InternalErrorException">The read failed in the database.</exception>
    Task<Invitee?> FindLiveInviteeAsync(string rawToken, CancellationToken cancellationToken);

    /// <summary>
    /// Whether confirm may link a login to this person.
    /// True when no invite names them (a plain signup), and when a live invite still does.
    /// False when every invite that names them is expired, revoked or accepted.
    /// </summary>
    /// <exception cref="Errors.InternalErrorException">The read failed in the database.</exception>
    Task<bool> MayLinkSignupAsync(Guid personId, CancellationToken cancellationToken);
}
