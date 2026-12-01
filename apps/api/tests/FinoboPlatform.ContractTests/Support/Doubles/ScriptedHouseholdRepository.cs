using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Stands in for household provisioning, the household read, the link write and the
/// member patch, so the onboarding, household and person endpoints can be exercised
/// without Postgres. <c>CreateAsync</c> leaves a stored household alone — create-account
/// discards the returned id — and installs one adult when <see cref="Household"/> is null
/// and <see cref="HasPerson"/> is true. The read, the link write and the patch are
/// scriptable through <see cref="Household"/>, whose starting point is <see cref="StoredHousehold"/>.
/// </summary>
internal sealed class ScriptedHouseholdRepository : IHouseholdRepository
{
    /// <summary>The day the fixture's birth and hire dates count from.</summary>
    internal static readonly DateOnly FixtureDay = new(2026, 9, 3);

    /// <summary>The household id the stored fixture answers with.</summary>
    internal static readonly Guid HouseholdId = Guid.Parse("3a9f7b1c-8e2d-4c6a-9b0f-1d4e6a2c8f51");

    /// <summary>The caller — the one adult with a login of their own.</summary>
    internal static readonly Guid CallerPersonId = Guid.Parse("3a9f7b1c-8e2d-4c6a-9b0f-1d4e6a2c8f52");

    /// <summary>A second adult with no login yet — the shape a later invite acceptance leaves.</summary>
    internal static readonly Guid SecondAdultPersonId = Guid.Parse("3a9f7b1c-8e2d-4c6a-9b0f-1d4e6a2c8f53");

    /// <summary>The one child on the stored fixture.</summary>
    internal static readonly Guid ChildPersonId = Guid.Parse("3a9f7b1c-8e2d-4c6a-9b0f-1d4e6a2c8f54");

    /// <summary>The raw token every scripted send answers with.</summary>
    internal const string RawInviteToken = "scripted-raw-token";

    /// <summary>
    /// One full adult (the caller), a bare second adult, and one part-time child. Birth and
    /// hire dates are fixed so the published date fields stay put; ages are derived at read time.
    /// </summary>
    internal static Household StoredHousehold() =>
        new(
            HouseholdId,
            [
                new HouseholdMemberRow(
                    CallerPersonId,
                    "Aase",
                    "Jensen",
                    FixtureDay.AddYears(-30),
                    "Sygeplejerske",
                    FixtureDay.AddYears(-5),
                    "aase@finobo.dk",
                    "+4512345678",
                    HasLogin: true,
                    IsSelf: true,
                    IsChild: false,
                    IsPartTime: false,
                    Economy: new CurrentIncome(45_000m, 28_000m)),
                new HouseholdMemberRow(
                    SecondAdultPersonId,
                    FirstName: null,
                    LastName: null,
                    DateOfBirth: null,
                    JobTitle: null,
                    HiredOn: null,
                    Email: null,
                    Phone: null,
                    HasLogin: false,
                    IsSelf: false,
                    IsChild: false,
                    IsPartTime: false,
                    Economy: new CurrentIncome(0m, 0m)),
                new HouseholdMemberRow(
                    ChildPersonId,
                    "Bo",
                    "Jensen",
                    FixtureDay.AddYears(-10),
                    JobTitle: null,
                    HiredOn: null,
                    Email: null,
                    Phone: null,
                    HasLogin: false,
                    IsSelf: false,
                    IsChild: true,
                    IsPartTime: true),
            ]);

    /// <summary>What the read answers. Null is a caller with no household yet.</summary>
    internal Household? Household { get; set; } = StoredHousehold();

    /// <summary>False is a caller with no person row. The read then stays not found.</summary>
    internal bool HasPerson { get; set; } = true;

    /// <summary>
    /// Recorded income for the fixture adults, oldest first. The household row keeps only the
    /// latest pair; this is what <see cref="FindIncomeHistoryAsync"/> answers.
    /// </summary>
    private readonly Dictionary<Guid, EconomySnapshot> _incomeHistories = new()
    {
        [CallerPersonId] = Recorded([40_000m, 45_000m], [25_000m, 28_000m]),
        [SecondAdultPersonId] = Recorded([0m], [0m]),
    };

    /// <summary>Set to make the read fail instead of answering.</summary>
    internal Exception? ReadFailure { get; set; }

    /// <summary>Set to make the link write fail instead of answering.</summary>
    internal Exception? LinkFailure { get; set; }

    /// <summary>The adult and child counts the last provisioning call asked for; null before any.</summary>
    internal (int Adults, int Children)? RequestedSize { get; private set; }

    /// <summary>The bank, expenses and salaries the last provisioning call was given; null before any.</summary>
    internal HouseholdEconomy? RequestedEconomy { get; private set; }

    public Task<Guid> CreateAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken)
    {
        RequestedSize = (adults, children);
        RequestedEconomy = economy;

        if (Household is not null || !HasPerson)
        {
            return Task.FromResult(Guid.Empty);
        }

        var householdId = Guid.NewGuid();
        Household = new Household(
            householdId,
            [
                new HouseholdMemberRow(
                    personId,
                    FirstName: null,
                    LastName: null,
                    DateOfBirth: null,
                    JobTitle: null,
                    HiredOn: null,
                    Email: null,
                    Phone: null,
                    HasLogin: true,
                    IsSelf: true,
                    IsChild: false,
                    IsPartTime: false),
            ]);

        return Task.FromResult(householdId);
    }

    /// <inheritdoc/>
    public Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken) =>
        Task.FromResult(HasPerson ? CallerPersonId : (Guid?)null);

    public Task<Household> FindHouseholdAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        if (ReadFailure is not null)
        {
            return Task.FromException<Household>(ReadFailure);
        }

        // As the real lookup does: no person row, or no household, is not found.
        return Household is null
            ? Task.FromException<Household>(new NotFoundException(AuthMessages.PersonNotFound))
            : Task.FromResult(Household);
    }

    /// <inheritdoc/>
    public Task<EconomySnapshot> FindIncomeHistoryAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken)
    {
        if (ReadFailure is { } failure)
        {
            return Task.FromException<EconomySnapshot>(failure);
        }

        if (Household is not { } household)
        {
            return Task.FromException<EconomySnapshot>(new NotFoundException(AuthMessages.PersonNotFound));
        }

        if (household.Members.FirstOrDefault(member => member.PersonId == personId) is not { IsChild: false, Economy: not null }
            || _incomeHistories.GetValueOrDefault(personId) is not { } history)
        {
            return Task.FromException<EconomySnapshot>(new NotFoundException(HouseholdMessages.MemberNotFound));
        }

        return Task.FromResult(history);
    }

    /// <summary>
    /// Appends a member to <see cref="Household"/> and mutates it in place, mirroring the real
    /// store closely enough that a test can shape a cap scenario just by shaping the fixture.
    /// </summary>
    public Task<Guid> LinkAsync(Guid authUserId, HouseholdMember member, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(member);

        if (LinkFailure is { } failure)
        {
            return Task.FromException<Guid>(failure);
        }

        if (Household is not { } household)
        {
            return Task.FromException<Guid>(new NotFoundException(AuthMessages.PersonNotFound));
        }

        var cap = member.IsChild ? HouseholdFieldRules.MaxChildren : HouseholdFieldRules.MaxHouseholdAdults;
        if (household.Members.Count(existingMember => existingMember.IsChild == member.IsChild) >= cap)
        {
            return Task.FromException<Guid>(new ConflictException(
                member.IsChild ? HouseholdMessages.ChildCapReached : HouseholdMessages.AdultCapReached));
        }

        var addedMember = new HouseholdMemberRow(
            Guid.NewGuid(),
            member.FirstName,
            member.LastName,
            member.DateOfBirth,
            member.IsChild ? null : member.JobTitle,
            member.IsChild ? null : member.HiredOn,
            member.Email,
            member.Phone,
            HasLogin: false,
            IsSelf: false,
            member.IsChild,
            member.IsPartTime);

        Household = household with { Members = [.. household.Members, addedMember] };

        return Task.FromResult(addedMember.PersonId);
    }

    /// <summary>
    /// Applies the patch to the matching member of <see cref="Household"/> in place.
    /// Discriminator and contact-lock rules live on the patch, same as the real store.
    /// </summary>
    public Task<Guid> PatchPersonAsync(
        Guid authUserId,
        Guid personId,
        HouseholdPersonPatch person,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);

        if (Household is not { } household)
        {
            return Task.FromException<Guid>(new NotFoundException(AuthMessages.PersonNotFound));
        }

        var members = household.Members.ToList();
        var index = members.FindIndex(candidate => candidate.PersonId == personId);

        if (index < 0)
        {
            return Task.FromException<Guid>(new NotFoundException(HouseholdMessages.MemberNotFound));
        }

        var member = members[index];
        person.GuardAgainst(member.IsChild, member.HasLogin);

        members[index] = member with
        {
            FirstName = person.FirstName.OrExisting(member.FirstName),
            LastName = person.LastName.OrExisting(member.LastName),
            DateOfBirth = person.DateOfBirth.OrExisting(member.DateOfBirth),
            JobTitle = person.JobTitle.OrExisting(member.JobTitle),
            HiredOn = person.HiredOn.OrExisting(member.HiredOn),
            Email = person.Email.OrExisting(member.Email),
            Phone = person.Phone.OrExisting(member.Phone),
            IsPartTime = person.IsPartTime.OrExisting(member.IsPartTime),
            Economy = person.Economy is { } economy ? AppendIncome(member, economy) : member.Economy,
        };

        Household = household with { Members = members };

        return Task.FromResult(member.PersonId);
    }

    /// <summary>Removes the matching member from <see cref="Household"/> in place.</summary>
    public Task<Guid> UnlinkAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken)
    {
        if (Household is not { } household)
        {
            return Task.FromException<Guid>(new NotFoundException(HouseholdMessages.MemberNotFound));
        }

        var member = household.Members.FirstOrDefault(candidate => candidate.PersonId == personId);

        if (member is null)
        {
            return Task.FromException<Guid>(new NotFoundException(HouseholdMessages.MemberNotFound));
        }

        if (member.HasLogin)
        {
            return Task.FromException<Guid>(new BadRequestException(HouseholdMessages.AdultWithLoginCannotBeUnlinked));
        }

        Household = household with
        {
            Members = [.. household.Members.Where(candidate => candidate.PersonId != personId)],
        };

        return Task.FromResult(member.PersonId);
    }

    private readonly Dictionary<Guid, HouseholdInviteSnapshot> _unmailedInvites = [];

    /// <summary>The saved invites that are neither live nor deleted.</summary>
    internal IReadOnlyCollection<HouseholdInviteSnapshot> UnmailedInvites => _unmailedInvites.Values;

    /// <summary>Holds the invite aside, leaving the live one as it is.</summary>
    public Task<HouseholdInviteIssued> SaveUnmailedInviteAsync(
        Guid authUserId,
        HouseholdInvite invite,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invite);

        if (Household is null)
        {
            return Task.FromException<HouseholdInviteIssued>(new NotFoundException(AuthMessages.PersonNotFound));
        }

        var now = DateTimeOffset.UtcNow;
        var issued = new HouseholdInviteIssued(Guid.NewGuid(), RawInviteToken, "Bjarne", AddedPlaceholder: false);
        _unmailedInvites[issued.InviteId] = new HouseholdInviteSnapshot(invite.Email, now.AddDays(1), now);

        return Task.FromResult(issued);
    }

    /// <summary>Makes the held invite the household's live one.</summary>
    public Task ReplaceLiveInviteAsync(
        Guid authUserId,
        HouseholdInvite invite,
        HouseholdInviteIssued mailed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mailed);

        if (Household is not { } household || !_unmailedInvites.Remove(mailed.InviteId, out var snapshot))
        {
            return Task.FromException(new InternalErrorException(HouseholdMessages.SendInviteFailed));
        }

        Household = household with { Invite = snapshot };

        return Task.CompletedTask;
    }

    /// <summary>Drops the held invite.</summary>
    public Task DeleteUnmailedInviteAsync(
        Guid authUserId,
        HouseholdInviteIssued unmailed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unmailed);

        _unmailedInvites.Remove(unmailed.InviteId);

        return Task.CompletedTask;
    }

    /// <summary>Clears the household's live invite.</summary>
    public Task<Guid?> RevokeInviteAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        if (Household is not { } household)
        {
            return Task.FromException<Guid?>(new NotFoundException(AuthMessages.PersonNotFound));
        }

        Household = household with { Invite = null };

        return Task.FromResult<Guid?>(household.Id);
    }

    /// <inheritdoc/>
    public Task<InviteLanding?> FindLiveInviteLandingAsync(string rawToken, CancellationToken cancellationToken) =>
        Task.FromResult(rawToken == RawInviteToken ? new InviteLanding(false) : null);

    /// <summary>Set to make <see cref="AcceptInviteAsync"/> throw instead of answering.</summary>
    internal Exception? AcceptInviteFailure { get; set; }

    /// <summary>Marks the live invite accepted. Lock order and the old household live in the real repository.</summary>
    public Task AcceptInviteAsync(Guid authUserId, string rawToken, CancellationToken cancellationToken)
    {
        if (AcceptInviteFailure is { } failure)
        {
            return Task.FromException(failure);
        }

        if (rawToken != RawInviteToken || Household is not { } household)
        {
            return Task.FromException(new BadRequestException(HouseholdMessages.InviteTokenInvalid));
        }

        Household = household with { Invite = null };

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<Guid?> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not exercised by the invite scenarios this double serves.");

    /// <summary>Set to make <see cref="LeaveAsync"/> throw instead of answering.</summary>
    internal Exception? LeaveFailure { get; set; }

    /// <inheritdoc/>
    public Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        if (LeaveFailure is { } failure)
        {
            return Task.FromException(failure);
        }

        if (Household is not { } household)
        {
            return Task.FromException(new NotFoundException(AuthMessages.PersonNotFound));
        }

        if (household.Members.Count(member => !member.IsChild && member.HasLogin) <= 1)
        {
            return Task.FromException(new BadRequestException(HouseholdMessages.LastAdultWithLoginCannotLeave));
        }

        Household = household with { Members = household.Members.Where(member => !member.IsSelf).ToList() };

        return Task.CompletedTask;
    }

    /// <summary>
    /// The resolved current pair, with a new history element when the pair changed. A figure
    /// the patch does not carry keeps the current one. The same pair is a no-op.
    /// </summary>
    private CurrentIncome AppendIncome(HouseholdMemberRow member, EconomyPatch economy)
    {
        var current = member.Economy;
        var (gross, net) = economy.Resolve(current?.GrossIncomeMonthly ?? 0, current?.NetIncomeMonthly ?? 0);

        if (current is not null && current.GrossIncomeMonthly == gross && current.NetIncomeMonthly == net)
        {
            return current;
        }

        var recorded = _incomeHistories.GetValueOrDefault(member.PersonId);
        IReadOnlyList<decimal> grossHistory = recorded is null ? [gross] : [.. recorded.GrossIncomeHistory, gross];
        IReadOnlyList<decimal> netHistory = recorded is null ? [net] : [.. recorded.NetIncomeHistory, net];
        _incomeHistories[member.PersonId] = Recorded(grossHistory, netHistory);

        return new CurrentIncome(gross, net);
    }

    // Of returns null only for two empty lists. These lists always hold the pair just written.
    private static EconomySnapshot Recorded(IReadOnlyList<decimal> gross, IReadOnlyList<decimal> net) =>
        EconomySnapshot.Of(gross, net) ?? throw new InvalidOperationException("Income history is empty.");
}
