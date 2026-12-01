using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Core.Modules.Household.Interfaces;

/// <summary>The household module's application service: provisioning, membership (including leave), and income reads.</summary>
public interface IHouseholdService
{
    /// <summary>
    /// Provisions the caller's household, or returns the one they already have.
    /// Idempotent, so this is safe to call more than once for the same person.
    /// </summary>
    /// <param name="economy">Written onto a new household only.</param>
    /// <returns>The household id.</returns>
    /// <exception cref="Errors.InternalErrorException">The write was refused.</exception>
    Task<Guid> CreateHouseholdAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken);

    /// <summary>
    /// The caller's household. A person row with no household is provisioned here:
    /// one adult and no children, then read back.
    /// </summary>
    /// <exception cref="Errors.NotFoundException">The caller has no <c>platform.person</c> row.</exception>
    Task<HouseholdSnapshot> GetHouseholdAsync(Guid authUserId, CancellationToken cancellationToken);

    /// <summary>Adds a person to the caller's household and answers the household as it now reads.</summary>
    /// <exception cref="Errors.NotFoundException">The caller has no household yet.</exception>
    /// <exception cref="Errors.ConflictException">The household already holds the maximum for that discriminator.</exception>
    Task<HouseholdSnapshot> LinkPersonAsync(Guid authUserId, HouseholdMember member, CancellationToken cancellationToken);

    /// <summary>Applies a partial update to a household member and returns the household.</summary>
    /// <exception cref="Errors.NotFoundException">The caller has no household, or that member is not in it.</exception>
    /// <exception cref="Errors.BadRequestException">The patch names a field this member cannot change, or net would exceed gross.</exception>
    Task<HouseholdSnapshot> PatchPersonAsync(Guid authUserId, Guid personId, HouseholdPersonPatch person, CancellationToken cancellationToken);

    /// <summary>Removes a member who has no login of their own and answers the household as it now reads.</summary>
    /// <exception cref="Errors.NotFoundException">The caller has no household, or that member is not in it.</exception>
    /// <exception cref="Errors.BadRequestException">The member has a login of their own.</exception>
    Task<HouseholdSnapshot> UnlinkPersonAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken);

    /// <summary>One adult member's current income.</summary>
    /// <exception cref="Errors.NotFoundException">
    /// The caller has no household, <paramref name="personId"/> is not an adult in it, or
    /// that member has no income.
    /// </exception>
    Task<CurrentIncome> GetMemberIncomeAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken);

    /// <summary>One adult member's recorded income, oldest first. The last element is current.</summary>
    /// <exception cref="Errors.NotFoundException">
    /// The caller has no household, <paramref name="personId"/> is not an adult in it, or
    /// that member has no income.
    /// </exception>
    Task<EconomySnapshot> GetMemberIncomeHistoryAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken);

    /// <summary>Unlinks the caller from their own household.</summary>
    /// <exception cref="Errors.NotFoundException">The caller has no household.</exception>
    /// <exception cref="Errors.BadRequestException">The caller is the last adult with a login.</exception>
    Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken);

    /// <summary>The person a signup with this invite token registers as.</summary>
    /// <exception cref="Errors.BadRequestException">The token is not a live invite, or the person has a login.</exception>
    Task<Guid> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken);
}
