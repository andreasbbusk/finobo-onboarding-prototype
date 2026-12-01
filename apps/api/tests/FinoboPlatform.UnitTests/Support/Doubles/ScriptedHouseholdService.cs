using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// The household service, scripted for signup. Only household creation and the invitee lookup answer;
/// every other member throws.
/// </summary>
internal sealed class ScriptedHouseholdService : IHouseholdService
{
    private const string Unused =
        "Not exercised by the onboarding scenarios this double serves.";

    /// <summary>The household id <see cref="CreateHouseholdAsync"/> answers with.</summary>
    internal static readonly Guid HouseholdId = Guid.Parse("6a1e4c90-8b27-4d53-9f01-3c7e2a5b8d44");

    /// <summary>Every call it received, named by the port method, in order.</summary>
    internal IReadOnlyList<string> Calls => _calls;

    private readonly List<string> _calls = [];

    /// <summary>The invited person a token resolves to; null is a dead token.</summary>
    internal Guid? InvitedPersonId { get; set; }

    /// <summary>How many household writes still refuse before one succeeds.</summary>
    internal int RefusalsRemaining { get; set; }

    /// <inheritdoc/>
    public Task<Guid> CreateHouseholdAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken)
    {
        _calls.Add(nameof(CreateHouseholdAsync));

        if (RefusalsRemaining > 0)
        {
            RefusalsRemaining--;
            return Task.FromException<Guid>(new InternalErrorException());
        }

        return Task.FromResult(HouseholdId);
    }

    /// <inheritdoc/>
    public Task<Guid> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken)
    {
        _calls.Add(nameof(FindSignupInvitedPersonAsync));
        return InvitedPersonId is { } invitedPersonId
            ? Task.FromResult(invitedPersonId)
            : Task.FromException<Guid>(new BadRequestException(HouseholdMessages.InviteTokenInvalid));
    }

    /// <inheritdoc/>
    public Task<HouseholdSnapshot> GetHouseholdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <inheritdoc/>
    public Task<HouseholdSnapshot> LinkPersonAsync(
        Guid authUserId,
        HouseholdMember member,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <inheritdoc/>
    public Task<HouseholdSnapshot> PatchPersonAsync(
        Guid authUserId,
        Guid personId,
        HouseholdPersonPatch person,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <inheritdoc/>
    public Task<HouseholdSnapshot> UnlinkPersonAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <inheritdoc/>
    public Task<CurrentIncome> GetMemberIncomeAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <inheritdoc/>
    public Task<EconomySnapshot> GetMemberIncomeHistoryAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);

    /// <inheritdoc/>
    public Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken) =>
        throw new NotSupportedException(Unused);
}
