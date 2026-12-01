using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// The household service for hosts that sign a customer up without Postgres.
/// Only creation answers; every other member throws.
/// </summary>
internal sealed class ScriptedHouseholdService : IHouseholdService
{
    private const string Unused = "Not exercised by the auth scenarios this double serves.";

    /// <summary>The household id <see cref="CreateHouseholdAsync"/> answers with.</summary>
    internal static readonly Guid HouseholdId = Guid.Parse("6a1e4c90-8b27-4d53-9f01-3c7e2a5b8d44");

    /// <summary>Creates the household plain signup asks for.</summary>
    public Task<Guid> CreateHouseholdAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken) =>
        Task.FromResult(HouseholdId);

    /// <summary>Not used by these hosts.</summary>
    public Task<Guid> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <summary>Not used by these hosts.</summary>
    public Task<HouseholdSnapshot> GetHouseholdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <summary>Not used by these hosts.</summary>
    public Task<HouseholdSnapshot> LinkPersonAsync(
        Guid authUserId,
        HouseholdMember member,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <summary>Not used by these hosts.</summary>
    public Task<HouseholdSnapshot> PatchPersonAsync(
        Guid authUserId,
        Guid personId,
        HouseholdPersonPatch person,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <summary>Not used by these hosts.</summary>
    public Task<HouseholdSnapshot> UnlinkPersonAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <summary>Not used by these hosts.</summary>
    public Task<CurrentIncome> GetMemberIncomeAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <summary>Not used by these hosts.</summary>
    public Task<EconomySnapshot> GetMemberIncomeHistoryAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <summary>Not used by these hosts.</summary>
    public Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);
}
