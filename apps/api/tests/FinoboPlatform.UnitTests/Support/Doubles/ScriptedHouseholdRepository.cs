using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// The household port, scripted for the invite-mail scenarios only. Every other member throws.
/// </summary>
internal sealed class ScriptedHouseholdRepository : IHouseholdRepository
{
    /// <summary>The inviting person's stored first name that a send hands back.</summary>
    internal string InviterFirstName { get; init; } = "Bjarne";

    /// <summary>The invites saved, in order.</summary>
    internal List<HouseholdInviteIssued> Saved { get; } = [];

    /// <summary>The saved invites made live, in order.</summary>
    internal List<HouseholdInviteIssued> MadeLive { get; } = [];

    /// <summary>The saved invites deleted, in order.</summary>
    internal List<HouseholdInviteIssued> Deleted { get; } = [];

    /// <summary>Hands back a token and records the save.</summary>
    public Task<HouseholdInviteIssued> SaveUnmailedInviteAsync(
        Guid authUserId,
        HouseholdInvite invite,
        CancellationToken cancellationToken)
    {
        var issued = new HouseholdInviteIssued(Guid.NewGuid(), "raw-token", InviterFirstName, AddedPlaceholder: false);
        Saved.Add(issued);

        return Task.FromResult(issued);
    }

    /// <summary>Records that the mailed invite went live.</summary>
    public Task ReplaceLiveInviteAsync(
        Guid authUserId,
        HouseholdInvite invite,
        HouseholdInviteIssued mailed,
        CancellationToken cancellationToken)
    {
        MadeLive.Add(mailed);

        return Task.CompletedTask;
    }

    /// <summary>Records that the unmailed invite was deleted.</summary>
    public Task DeleteUnmailedInviteAsync(
        Guid authUserId,
        HouseholdInviteIssued unmailed,
        CancellationToken cancellationToken)
    {
        Deleted.Add(unmailed);

        return Task.CompletedTask;
    }

    public Task<Guid> CreateAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task<Household> FindHouseholdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task<Guid> LinkAsync(Guid authUserId, HouseholdMember member, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task<Guid> PatchPersonAsync(
        Guid authUserId,
        Guid personId,
        HouseholdPersonPatch person,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task<Guid> UnlinkAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task<EconomySnapshot> FindIncomeHistoryAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task<Guid?> RevokeInviteAsync(Guid authUserId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task<InviteLanding?> FindLiveInviteLandingAsync(string rawToken, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task AcceptInviteAsync(Guid authUserId, string rawToken, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task<Guid?> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    public Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");
}
