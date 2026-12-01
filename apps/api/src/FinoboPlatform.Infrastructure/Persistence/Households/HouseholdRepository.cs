using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Households;

/// <summary>
/// The household port, handing each area to the class that owns it.
/// See <c>apps/api/docs/modules/household.md</c>.
/// </summary>
internal sealed class HouseholdRepository : IHouseholdRepository, IInviteeRepository
{
    private readonly HouseholdProvisioning _provisioning;
    private readonly HouseholdLookup _lookup;
    private readonly HouseholdIncomeHistory _incomeHistory;
    private readonly HouseholdMembership _membership;
    private readonly HouseholdMemberPatching _patching;
    private readonly HouseholdLeaving _leaving;
    private readonly HouseholdInviteSending _inviteSending;
    private readonly HouseholdInviteRevocation _inviteRevocation;
    private readonly HouseholdInviteLanding _inviteLanding;
    private readonly HouseholdInviteAcceptance _inviteAcceptance;
    private readonly HouseholdInviteSignup _inviteSignup;

    /// <summary>Builds every area over the same scope factory, logger category and clock.</summary>
    /// <param name="inviteLifetime">How long a sent invite stays acceptable.</param>
    public HouseholdRepository(
        PlatformScopeFactory scopes,
        IPersonDirectory people,
        ILogger<HouseholdRepository> logger,
        TimeProvider clock,
        TimeSpan inviteLifetime)
    {
        _provisioning = new HouseholdProvisioning(scopes, logger);
        _lookup = new HouseholdLookup(scopes, people, logger, clock);
        _incomeHistory = new HouseholdIncomeHistory(scopes, people, logger);
        _membership = new HouseholdMembership(scopes, logger);
        _patching = new HouseholdMemberPatching(scopes, logger);
        _leaving = new HouseholdLeaving(scopes, logger);
        _inviteSending = new HouseholdInviteSending(scopes, logger, clock, inviteLifetime);
        _inviteRevocation = new HouseholdInviteRevocation(scopes, logger, clock);
        _inviteLanding = new HouseholdInviteLanding(scopes, logger, clock);
        _inviteAcceptance = new HouseholdInviteAcceptance(scopes, logger, clock);
        _inviteSignup = new HouseholdInviteSignup(scopes, logger, clock);
    }

    /// <inheritdoc/>
    public Task<Guid> CreateAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken) =>
        _provisioning.CreateAsync(personId, adults, children, economy, cancellationToken);

    /// <inheritdoc/>
    public Task<Household> FindHouseholdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        _lookup.FindHouseholdAsync(authUserId, cancellationToken);

    /// <inheritdoc/>
    public Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        _lookup.FindPersonIdAsync(authUserId, cancellationToken);

    /// <inheritdoc/>
    public Task<EconomySnapshot> FindIncomeHistoryAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken) =>
        _incomeHistory.FindIncomeHistoryAsync(authUserId, personId, cancellationToken);

    /// <inheritdoc/>
    public Task<Guid> LinkAsync(Guid authUserId, HouseholdMember member, CancellationToken cancellationToken) =>
        _membership.LinkAsync(authUserId, member, cancellationToken);

    /// <inheritdoc/>
    public Task<Guid> UnlinkAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken) =>
        _membership.UnlinkAsync(authUserId, personId, cancellationToken);

    /// <inheritdoc/>
    public Task<Guid> PatchPersonAsync(
        Guid authUserId,
        Guid personId,
        HouseholdPersonPatch person,
        CancellationToken cancellationToken) =>
        _patching.PatchPersonAsync(authUserId, personId, person, cancellationToken);

    /// <inheritdoc/>
    public Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken) =>
        _leaving.LeaveAsync(authUserId, cancellationToken);

    /// <inheritdoc/>
    public Task<HouseholdInviteIssued> SaveUnmailedInviteAsync(
        Guid authUserId,
        HouseholdInvite invite,
        CancellationToken cancellationToken) =>
        _inviteSending.SaveUnmailedInviteAsync(authUserId, invite, cancellationToken);

    /// <inheritdoc/>
    public Task ReplaceLiveInviteAsync(
        Guid authUserId,
        HouseholdInvite invite,
        HouseholdInviteIssued mailed,
        CancellationToken cancellationToken) =>
        _inviteSending.ReplaceLiveInviteAsync(authUserId, invite, mailed, cancellationToken);

    /// <inheritdoc/>
    public Task DeleteUnmailedInviteAsync(
        Guid authUserId,
        HouseholdInviteIssued unmailed,
        CancellationToken cancellationToken) =>
        _inviteSending.DeleteUnmailedInviteAsync(authUserId, unmailed, cancellationToken);

    /// <inheritdoc/>
    public Task<Guid?> RevokeInviteAsync(Guid authUserId, CancellationToken cancellationToken) =>
        _inviteRevocation.RevokeInviteAsync(authUserId, cancellationToken);

    /// <inheritdoc/>
    public Task<InviteLanding?> FindLiveInviteLandingAsync(string rawToken, CancellationToken cancellationToken) =>
        _inviteLanding.FindLiveInviteLandingAsync(rawToken, cancellationToken);

    /// <inheritdoc/>
    public Task<Invitee?> FindLiveInviteeAsync(string rawToken, CancellationToken cancellationToken) =>
        _inviteLanding.FindLiveInviteeAsync(rawToken, cancellationToken);

    /// <inheritdoc/>
    public Task<bool> MayLinkSignupAsync(Guid personId, CancellationToken cancellationToken) =>
        _inviteSignup.MayLinkSignupAsync(personId, cancellationToken);

    /// <inheritdoc/>
    public Task AcceptInviteAsync(Guid authUserId, string rawToken, CancellationToken cancellationToken) =>
        _inviteAcceptance.AcceptInviteAsync(authUserId, rawToken, cancellationToken);

    /// <inheritdoc/>
    public Task<Guid?> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken) =>
        _inviteSignup.FindSignupInvitedPersonAsync(rawToken, cancellationToken);
}
