using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Core.Modules.Household;

/// <summary>
/// The household module's application service: provisioning, membership, income reads,
/// and — as the first implementer of <see cref="IInvite{TDraft}"/> — the invite lifecycle.
/// </summary>
public sealed class HouseholdService(
    IHouseholdRepository repository,
    IEmailClient email,
    PlusAddressPolicy plusAddresses,
    Uri? inviteLandingUrl)
    : IHouseholdService, IInvite<HouseholdInvite>
{
    /// <inheritdoc/>
    public Task<Guid> CreateHouseholdAsync(
        Guid personId,
        int adults,
        int children,
        HouseholdEconomy economy,
        CancellationToken cancellationToken) =>
        repository.CreateAsync(personId, adults, children, economy, cancellationToken);

    /// <inheritdoc/>
    public async Task<HouseholdSnapshot> GetHouseholdAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        try
        {
            return HouseholdSnapshot.Of(await repository.FindHouseholdAsync(authUserId, cancellationToken));
        }
        catch (NotFoundException)
        {
            if (await repository.FindPersonIdAsync(authUserId, cancellationToken) is not Guid personId)
            {
                throw;
            }

            // The write is idempotent, so two reads that both miss cannot leave two households.
            await CreateHouseholdAsync(personId, adults: 1, children: 0, HouseholdEconomy.None, cancellationToken);

            return HouseholdSnapshot.Of(await repository.FindHouseholdAsync(authUserId, cancellationToken));
        }
    }

    /// <inheritdoc/>
    public async Task<HouseholdSnapshot> LinkPersonAsync(
        Guid authUserId,
        HouseholdMember member,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(member);

        await repository.LinkAsync(authUserId, member, cancellationToken);

        return await GetHouseholdAsync(authUserId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<HouseholdSnapshot> PatchPersonAsync(
        Guid authUserId,
        Guid personId,
        HouseholdPersonPatch person,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);

        await repository.PatchPersonAsync(authUserId, personId, person, cancellationToken);

        return await GetHouseholdAsync(authUserId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<HouseholdSnapshot> UnlinkPersonAsync(Guid authUserId, Guid personId, CancellationToken cancellationToken)
    {
        await repository.UnlinkAsync(authUserId, personId, cancellationToken);

        return await GetHouseholdAsync(authUserId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<CurrentIncome> GetMemberIncomeAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken)
    {
        var snapshot = await GetHouseholdAsync(authUserId, cancellationToken);
        var member = snapshot.Adults.FirstOrDefault(candidate => candidate.PersonId == personId);

        return member?.Economy ?? throw new NotFoundException(HouseholdMessages.MemberNotFound);
    }

    /// <inheritdoc/>
    public Task<EconomySnapshot> GetMemberIncomeHistoryAsync(
        Guid authUserId,
        Guid personId,
        CancellationToken cancellationToken) =>
        repository.FindIncomeHistoryAsync(authUserId, personId, cancellationToken);

    /// <inheritdoc/>
    public Task LeaveAsync(Guid authUserId, CancellationToken cancellationToken) =>
        repository.LeaveAsync(authUserId, cancellationToken);

    /// <inheritdoc/>
    /// <exception cref="Errors.BadRequestException">An address the plus-address policy refuses.</exception>
    public async Task CreateAsync(Guid actorAuthUserId, HouseholdInvite invite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invite);

        plusAddresses.ThrowIfRefused(invite.Email);

        var landingUrl = RequireInviteLandingUrl();

        var unmailed = await repository.SaveUnmailedInviteAsync(actorAuthUserId, invite, cancellationToken);

        if (!await TryMailInviteAsync(invite, unmailed, landingUrl, cancellationToken))
        {
            await repository.DeleteUnmailedInviteAsync(actorAuthUserId, unmailed, cancellationToken);
            throw new InternalErrorException(HouseholdMessages.SendInviteMailFailed);
        }

        await repository.ReplaceLiveInviteAsync(actorAuthUserId, invite, unmailed, cancellationToken);
    }

    /// <summary>Mails the link while the raw token is still in scope.</summary>
    /// <returns>Whether the mail was delivered.</returns>
    private async Task<bool> TryMailInviteAsync(
        HouseholdInvite invite,
        HouseholdInviteIssued issued,
        Uri landingUrl,
        CancellationToken cancellationToken)
    {
        // The invitee's name is the one the caller typed. The inviter's is the stored first name.
        // Both reach the mail only through the template, which encodes them.
        var mail = EmailTemplate.Load("household-invite").Render(new Dictionary<string, string>
        {
            ["inviterFirstName"] = NameKeptInSubject(issued.InviterFirstName),
            ["firstName"] = invite.FirstName,
            ["link"] = InviteLink(landingUrl, issued.RawToken).AbsoluteUri,
        });
        var message = new EmailMessage(
            EmailKind.Account,
            invite.Email,
            mail.Subject,
            mail.Html,
            $"household-invite/{issued.InviteId}");

        var delivery = await email.SendAsync(message, cancellationToken);

        return delivery.Delivered;
    }

    private static string NameKeptInSubject(string storedFirstName) =>
        new string([.. storedFirstName.Where(IsKeptInSubject)]).Trim();

    private static bool IsKeptInSubject(char character) => !char.IsControl(character);

    /// <summary>The configured landing URL an invite mail may point at.</summary>
    /// <exception cref="InvalidOperationException">No web URL is configured.</exception>
    private Uri RequireInviteLandingUrl() =>
        inviteLandingUrl is not { } landingUrl
            ? throw new InvalidOperationException(
                "No callback URL is configured, so the invite email has no destination. " +
                "Set Auth:WebAppUrl (Auth__WebAppUrl as an environment variable).")
            : landingUrl;

    /// <summary>Where the invite mail's link is told to land.</summary>
    private static Uri InviteLink(Uri landingUrl, string rawToken) =>
        new($"{landingUrl}?token={Uri.EscapeDataString(rawToken)}");

    /// <inheritdoc/>
    public Task RevokeAsync(Guid actorAuthUserId, CancellationToken cancellationToken) =>
        repository.RevokeInviteAsync(actorAuthUserId, cancellationToken);

    /// <inheritdoc/>
    public Task AcceptAsync(Guid actorAuthUserId, string rawToken, CancellationToken cancellationToken) =>
        repository.AcceptInviteAsync(actorAuthUserId, rawToken, cancellationToken);

    /// <inheritdoc/>
    public async Task<InviteLanding> FindLandingAsync(string rawToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawToken);

        return await repository.FindLiveInviteLandingAsync(rawToken, cancellationToken)
            ?? throw new NotFoundException(HouseholdMessages.InviteNotFound);
    }

    /// <inheritdoc/>
    public async Task<Guid> FindSignupInvitedPersonAsync(string rawToken, CancellationToken cancellationToken) =>
        await repository.FindSignupInvitedPersonAsync(rawToken, cancellationToken)
            ?? throw new BadRequestException(HouseholdMessages.InviteTokenInvalid);
}
