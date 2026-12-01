using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Core.Modules.Household.Interfaces;

/// <summary>
/// The household writes, the household read, and one member's income history, behind a
/// port <c>Core</c> owns. The writes run in a <c>service_role</c> scope of their own; the
/// reads run as the signed-in caller, under RLS, the same split as the dashboard's read.
/// </summary>
public interface IHouseholdRepository
{
    /// <summary>
    /// Provisions the caller's household, or returns the one they already have.
    /// </summary>
    /// <param name="economy">Written onto a new household only.</param>
    /// <returns>The household id.</returns>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task<Guid> CreateAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken);

    /// <summary>The caller's household, before age is derived.</summary>
    /// <exception cref="Errors.NotFoundException">They have no person row, or a person row with no household.</exception>
    /// <exception cref="Errors.InternalErrorException">The read failed in the database.</exception>
    Task<Household> FindHouseholdAsync(Guid authUserId, CancellationToken cancellationToken);

    /// <summary>The caller's person id.</summary>
    /// <returns>The id, or <see langword="null"/> when the caller has no person row.</returns>
    /// <exception cref="Errors.InternalErrorException">The lookup failed in the database.</exception>
    Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken);

    /// <summary>Adds a member to the caller's household.</summary>
    /// <returns>The new person's id.</returns>
    /// <exception cref="Errors.NotFoundException">The caller has no household yet.</exception>
    /// <exception cref="Errors.ConflictException">The household is already at the cap for that member.</exception>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task<Guid> LinkAsync(Guid authUserId, HouseholdMember member, CancellationToken cancellationToken);

    /// <summary>Applies a partial update to a household member.</summary>
    /// <returns>The person's id.</returns>
    /// <exception cref="Errors.NotFoundException">The caller has no household, or that member is not in it.</exception>
    /// <exception cref="Errors.BadRequestException">The patch names a field this member cannot change, or net would exceed gross.</exception>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task<Guid> PatchPersonAsync(Guid authUserId, Guid personId, HouseholdPersonPatch person, CancellationToken cancellationToken);

    /// <summary>Removes a household member who has no login of their own.</summary>
    /// <returns>The person's id.</returns>
    /// <exception cref="Errors.NotFoundException">The caller has no household, or that member is not in it.</exception>
    /// <exception cref="Errors.BadRequestException">The member has a login of their own.</exception>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task<Guid> UnlinkAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken);

    /// <summary>One adult member's recorded income, oldest first.</summary>
    /// <returns>The recorded income. The last element is current.</returns>
    /// <exception cref="Errors.NotFoundException">
    /// The caller has no household, that member is not an adult in it, or has no income.
    /// </exception>
    /// <exception cref="Errors.InternalErrorException">The read failed in the database.</exception>
    Task<EconomySnapshot> FindIncomeHistoryAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken);

    /// <summary>Saves an invite for the caller's household that is not live until it is mailed.</summary>
    /// <returns>The new invite's id and the raw token to mail.</returns>
    /// <exception cref="Errors.NotFoundException">The caller has no household.</exception>
    /// <exception cref="Errors.BadRequestException">The email is the caller's, the other adult's, or the household already has two logged-in adults.</exception>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task<HouseholdInviteIssued> SaveUnmailedInviteAsync(Guid authUserId, HouseholdInvite invite, CancellationToken cancellationToken);

    /// <summary>Revokes the caller's live invite and makes the mailed one live in its place.</summary>
    /// <exception cref="Errors.NotFoundException">The caller has no household.</exception>
    /// <exception cref="Errors.BadRequestException">The household changed so the invite is no longer allowed.</exception>
    /// <exception cref="Errors.InternalErrorException">The unmailed invite is gone, or the write was refused.</exception>
    Task ReplaceLiveInviteAsync(Guid authUserId, HouseholdInvite invite, HouseholdInviteIssued mailed, CancellationToken cancellationToken);

    /// <summary>Deletes an invite whose mail was not delivered, and the placeholder saving it added.</summary>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task DeleteUnmailedInviteAsync(Guid authUserId, HouseholdInviteIssued unmailed, CancellationToken cancellationToken);

    /// <summary>Revokes the caller's live invite, if any.</summary>
    /// <returns>The household id.</returns>
    /// <exception cref="Errors.NotFoundException">The caller has no household.</exception>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task<Guid?> RevokeInviteAsync(Guid authUserId, CancellationToken cancellationToken);

    /// <summary>The live invite for <paramref name="rawToken"/>, if any.</summary>
    /// <returns>
    /// Whether the invited person already has a login, or <see langword="null"/> where
    /// there is no live invite for that token.
    /// </returns>
    /// <exception cref="Errors.InternalErrorException">The read failed in the database.</exception>
    Task<InviteLanding?> FindLiveInviteLandingAsync(string rawToken, CancellationToken cancellationToken);

    /// <summary>Moves the invited person into the inviter's household.</summary>
    /// <exception cref="Errors.BadRequestException">No live invite for this caller: unknown, expired, revoked, accepted, or someone else.</exception>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task AcceptInviteAsync(Guid authUserId, string rawToken, CancellationToken cancellationToken);

    /// <summary>The invited person of a live invite, while they have no login.</summary>
    /// <returns><see langword="null"/> when the token is not a live invite, or the person has a login.</returns>
    /// <exception cref="Errors.InternalErrorException">The read failed.</exception>
    Task<Guid?> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken);

    /// <summary>Unlinks the caller from their own household.</summary>
    /// <exception cref="Errors.NotFoundException">The caller has no household.</exception>
    /// <exception cref="Errors.BadRequestException">The caller is the last adult with a login.</exception>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken);
}
