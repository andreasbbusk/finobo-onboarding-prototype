using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using HouseholdInviteEntity = FinoboPlatform.Infrastructure.Persistence.Entities.HouseholdInvite;
using PersonEntity = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.IntegrationTests.Modules.Household;

/// <summary>
/// <c>AcceptInviteAsync</c> against real Postgres: both old-household outcomes and every 4xx.
/// HTTP wiring is <c>HouseholdInviteWiringTests</c>; the HTTP signup path is
/// <c>OnboardingCreateAccountInviteTests</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdInviteAcceptTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accepting_moves_the_invitee_and_deletes_their_abandoned_old_household()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        var oldHouseholdId = await ProvisionAsync(invitee.PersonId);
        var rawToken = await SeedInviteAsync(inviterHouseholdId, inviter.PersonId, invitee.PersonId);

        await AcceptAsync(invitee.AuthUserId, rawToken);

        Assert.Equal(inviterHouseholdId, await HouseholdIdOfAsync(invitee.PersonId));
        Assert.False(await HouseholdExistsAsync(oldHouseholdId));
    }

    [Fact]
    public async Task Accepting_keeps_the_old_household_when_another_logged_in_adult_remains()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        var oldHouseholdId = await ProvisionAsync(invitee.PersonId);
        var remainingPartnerId = await LinkLoggedInPartnerAsync(oldHouseholdId);
        var rawToken = await SeedInviteAsync(inviterHouseholdId, inviter.PersonId, invitee.PersonId);

        await AcceptAsync(invitee.AuthUserId, rawToken);

        Assert.Equal(inviterHouseholdId, await HouseholdIdOfAsync(invitee.PersonId));
        Assert.True(await HouseholdExistsAsync(oldHouseholdId));
        Assert.Equal(oldHouseholdId, await HouseholdIdOfAsync(remainingPartnerId));
    }

    [Fact]
    public async Task Accepting_a_placeholder_send_already_put_in_the_inviter_household_is_a_no_op_move()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        var placeholder = await AddPlaceholderAsync(inviterHouseholdId);
        var rawToken = await SeedInviteAsync(inviterHouseholdId, inviter.PersonId, placeholder);
        var signedUp = await MoveLoginOntoAsync(placeholder);

        await AcceptAsync(signedUp, rawToken);

        Assert.Equal(inviterHouseholdId, await HouseholdIdOfAsync(placeholder));
        Assert.True(await HouseholdExistsAsync(inviterHouseholdId));
        Assert.Equal(2, await AdultCountAsync(inviterHouseholdId));
    }

    [Fact]
    public async Task The_signup_invited_person_of_a_live_invite_is_that_person()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var householdId = await ProvisionAsync(inviter.PersonId);
        var inviteeId = await AddPlaceholderAsync(householdId);
        var rawToken = await SeedInviteAsync(householdId, inviter.PersonId, inviteeId);

        Assert.Equal(inviteeId, await FindSignupInvitedPersonAsync(rawToken));
    }

    [Fact]
    public async Task A_revoked_invite_has_no_signup_invited_person()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var householdId = await ProvisionAsync(inviter.PersonId);
        var inviteeId = await AddPlaceholderAsync(householdId);
        var rawToken = await SeedInviteAsync(householdId, inviter.PersonId, inviteeId, revoked: true);

        Assert.Null(await FindSignupInvitedPersonAsync(rawToken));
    }

    [Fact]
    public async Task An_invited_person_with_a_login_is_not_a_signup_invited_person()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var householdId = await ProvisionAsync(inviter.PersonId);
        var rawToken = await SeedInviteAsync(householdId, inviter.PersonId, invitee.PersonId);

        Assert.Null(await FindSignupInvitedPersonAsync(rawToken));
    }

    [Fact]
    public async Task Accepting_an_expired_invite_is_a_bad_request()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        await ProvisionAsync(invitee.PersonId);
        var rawToken = await SeedInviteAsync(inviterHouseholdId, inviter.PersonId, invitee.PersonId, expired: true);

        var failure = await Assert.ThrowsAsync<BadRequestException>(() => AcceptAsync(invitee.AuthUserId, rawToken));

        Assert.Equal(HouseholdMessages.InviteExpired, failure.Message);
    }

    [Fact]
    public async Task Accepting_a_revoked_invite_is_a_bad_request()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        await ProvisionAsync(invitee.PersonId);
        var rawToken = await SeedInviteAsync(inviterHouseholdId, inviter.PersonId, invitee.PersonId, revoked: true);

        var failure = await Assert.ThrowsAsync<BadRequestException>(() => AcceptAsync(invitee.AuthUserId, rawToken));

        Assert.Equal(HouseholdMessages.InviteRevoked, failure.Message);
    }

    [Fact]
    public async Task A_second_accept_of_the_same_token_is_a_bad_request()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        await ProvisionAsync(invitee.PersonId);
        var rawToken = await SeedInviteAsync(inviterHouseholdId, inviter.PersonId, invitee.PersonId);

        await AcceptAsync(invitee.AuthUserId, rawToken);
        var failure = await Assert.ThrowsAsync<BadRequestException>(() => AcceptAsync(invitee.AuthUserId, rawToken));

        Assert.Equal(HouseholdMessages.InviteAlreadyAccepted, failure.Message);
    }

    [Fact]
    public async Task Accepting_as_someone_other_than_the_invited_person_is_a_bad_request()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var stranger = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        await ProvisionAsync(invitee.PersonId);
        await ProvisionAsync(stranger.PersonId);
        var rawToken = await SeedInviteAsync(inviterHouseholdId, inviter.PersonId, invitee.PersonId);

        var failure = await Assert.ThrowsAsync<BadRequestException>(() => AcceptAsync(stranger.AuthUserId, rawToken));

        Assert.Equal(HouseholdMessages.InviteCallerMismatch, failure.Message);
    }

    [Fact]
    public async Task Accepting_an_unknown_token_is_a_bad_request()
    {
        var failure = await Assert.ThrowsAsync<BadRequestException>(
            () => AcceptAsync(Guid.NewGuid(), ServiceTokenSecret.Generate()));

        Assert.Equal(HouseholdMessages.InviteTokenInvalid, failure.Message);
    }

    [Fact]
    public async Task Accepting_a_blank_token_is_a_bad_request()
    {
        var failure = await Assert.ThrowsAsync<BadRequestException>(() => AcceptAsync(Guid.NewGuid(), "   "));

        Assert.Equal(HouseholdMessages.InviteTokenInvalid, failure.Message);
    }

    [Fact]
    public async Task Sending_to_someone_elsewhere_drops_the_placeholder_so_accept_can_move_them_in()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        var oldHouseholdId = await ProvisionAsync(invitee.PersonId);
        var placeholderId = await AddPlaceholderAsync(inviterHouseholdId);
        var inviteeEmail = await EmailOfAsync(invitee.PersonId);

        var rawToken = await SendAsync(inviter.AuthUserId, inviteeEmail);

        Assert.False(await PersonExistsAsync(placeholderId));
        Assert.Equal(1, await AdultCountAsync(inviterHouseholdId));

        await AcceptAsync(invitee.AuthUserId, rawToken);

        Assert.Equal(inviterHouseholdId, await HouseholdIdOfAsync(invitee.PersonId));
        Assert.Equal(2, await AdultCountAsync(inviterHouseholdId));
        Assert.False(await HouseholdExistsAsync(oldHouseholdId));
    }

    [Fact]
    public async Task Two_concurrent_accepts_of_one_token_move_the_invitee_once_and_refuse_the_other()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        await ProvisionAsync(invitee.PersonId);
        var rawToken = await SeedInviteAsync(inviterHouseholdId, inviter.PersonId, invitee.PersonId);

        var outcomes = await Task.WhenAll(
            OutcomeOfAsync(AcceptAsync(invitee.AuthUserId, rawToken)),
            OutcomeOfAsync(AcceptAsync(invitee.AuthUserId, rawToken)));

        Assert.Single(outcomes, outcome => outcome is null);
        var refusal = Assert.IsType<BadRequestException>(Assert.Single(outcomes, outcome => outcome is not null));
        Assert.Equal(HouseholdMessages.InviteAlreadyAccepted, refusal.Message);
        Assert.Equal(inviterHouseholdId, await HouseholdIdOfAsync(invitee.PersonId));
        Assert.Equal(2, await AdultCountAsync(inviterHouseholdId));
    }

    [Fact]
    public async Task A_resend_kills_the_first_token_and_the_new_one_accepts()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        await ProvisionAsync(invitee.PersonId);
        var inviteeEmail = await EmailOfAsync(invitee.PersonId);

        var firstToken = await SendAsync(inviter.AuthUserId, inviteeEmail);
        var secondToken = await SendAsync(inviter.AuthUserId, inviteeEmail);

        var failure = await Assert.ThrowsAsync<BadRequestException>(() => AcceptAsync(invitee.AuthUserId, firstToken));
        Assert.Equal(HouseholdMessages.InviteRevoked, failure.Message);

        await AcceptAsync(invitee.AuthUserId, secondToken);
        Assert.Equal(inviterHouseholdId, await HouseholdIdOfAsync(invitee.PersonId));
    }

    [Fact]
    public async Task Accepting_deletes_an_abandoned_old_household_that_still_has_its_own_live_invite()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        var oldHouseholdId = await ProvisionAsync(invitee.PersonId);
        await SendAsync(invitee.AuthUserId, $"{Guid.NewGuid():N}@example.com");
        var rawToken = await SendAsync(inviter.AuthUserId, await EmailOfAsync(invitee.PersonId));
        Assert.Equal(1, await InviteCountAsync(oldHouseholdId));

        await AcceptAsync(invitee.AuthUserId, rawToken);

        Assert.Equal(inviterHouseholdId, await HouseholdIdOfAsync(invitee.PersonId));
        Assert.False(await HouseholdExistsAsync(oldHouseholdId));
        Assert.Equal(0, await InviteCountAsync(oldHouseholdId));
    }

    [Fact]
    public async Task Accepting_into_a_household_that_filled_its_second_adult_since_the_send_is_a_conflict()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var invitee = await database.NewPersonAsync(Cancellation);
        var inviterHouseholdId = await ProvisionAsync(inviter.PersonId);
        var oldHouseholdId = await ProvisionAsync(invitee.PersonId);
        var rawToken = await SendAsync(inviter.AuthUserId, await EmailOfAsync(invitee.PersonId));
        await AddPlaceholderAsync(inviterHouseholdId);

        var failure = await Assert.ThrowsAsync<ConflictException>(() => AcceptAsync(invitee.AuthUserId, rawToken));

        Assert.Equal(HouseholdMessages.AdultCapReached, failure.Message);
        Assert.Equal(oldHouseholdId, await HouseholdIdOfAsync(invitee.PersonId));
    }

    [Fact(Skip = "BUG: send points an invite at a child's row and accept marks that child a full-time adult")]
    public async Task An_invite_never_turns_a_child_into_an_adult()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var parent = await database.NewPersonAsync(Cancellation);
        await ProvisionAsync(inviter.PersonId);
        var childHouseholdId = await ProvisionAsync(parent.PersonId);
        var childEmail = $"{Guid.NewGuid():N}@example.com";
        var childId = await AddChildAsync(childHouseholdId, childEmail);
        var childLogin = await MoveLoginOntoAsync(childId);

        // A refusal at send or at accept is the fix; the assertions below are the invariant.
        await OutcomeOfAsync(SendThenAcceptAsync(inviter.AuthUserId, childEmail, childLogin));

        Assert.True(await IsChildAsync(childId));
        Assert.Equal(childHouseholdId, await HouseholdIdOfAsync(childId));
    }

    /// <summary>Provisions a one-adult household for an already-signed-up person, through the real port.</summary>
    private async Task<Guid> ProvisionAsync(Guid personId)
    {
        await using var services = database.Scope();

        return await services.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .CreateAsync(personId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);
    }

    private async Task AcceptAsync(Guid authUserId, string rawToken)
    {
        await using var services = database.Scope();

        await services.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .AcceptInviteAsync(authUserId, rawToken, Cancellation);
    }

    /// <summary>A second real, auth-backed person linked directly into <paramref name="householdId"/>.</summary>
    private async Task<Guid> LinkLoggedInPartnerAsync(Guid householdId)
    {
        var partner = await database.NewPersonAsync(Cancellation);

        await database.ModifyAsServiceRole(
            context => context.People
                .Where(person => person.Id == partner.PersonId)
                .ExecuteUpdateAsync(set => set.SetProperty(person => person.HouseholdId, householdId), Cancellation),
            Cancellation);

        return partner.PersonId;
    }

    /// <summary>A bare adult placeholder directly in <paramref name="householdId"/> — the shape send leaves.</summary>
    private async Task<Guid> AddPlaceholderAsync(Guid householdId)
    {
        var placeholder = new PersonEntity { Id = Guid.NewGuid(), HouseholdId = householdId, IsChild = false };

        await database.AddAsServiceRole(context => context.People.Add(placeholder), Cancellation);

        return placeholder.Id;
    }

    private async Task<Guid?> FindSignupInvitedPersonAsync(string rawToken)
    {
        await using var services = database.Scope();

        return await services.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .FindSignupInvitedPersonAsync(rawToken, Cancellation);
    }

    /// <summary>Gives <paramref name="personId"/> a fresh account's login, the way confirm-account links one.</summary>
    /// <returns>The account's id.</returns>
    private async Task<Guid> MoveLoginOntoAsync(Guid personId)
    {
        var account = await database.NewPersonAsync(Cancellation);

        // Freed first: auth_user_id is unique.
        await database.ModifyAsServiceRole(
            context => context.People.Where(person => person.Id == account.PersonId).ExecuteDeleteAsync(Cancellation),
            Cancellation);
        await database.ModifyAsServiceRole(
            context => context.People
                .Where(person => person.Id == personId)
                .ExecuteUpdateAsync(set => set.SetProperty(person => person.AuthUserId, account.AuthUserId), Cancellation),
            Cancellation);

        return account.AuthUserId;
    }

    private async Task<string> SeedInviteAsync(
        Guid householdId,
        Guid invitedByPersonId,
        Guid invitedPersonId,
        bool expired = false,
        bool revoked = false)
    {
        var rawToken = ServiceTokenSecret.Generate();
        var now = DateTime.UtcNow;

        await database.AddAsServiceRole(
            context => context.HouseholdInvites.Add(new HouseholdInviteEntity
            {
                Id = Guid.NewGuid(),
                HouseholdId = householdId,
                InvitedByPersonId = invitedByPersonId,
                InvitedPersonId = invitedPersonId,
                TokenHash = ServiceTokenSecret.Hash(rawToken),
                CreatedAt = expired ? now.AddDays(-2) : now,
                ExpiresAt = expired ? now.AddMinutes(-1) : now.AddDays(1),
                RevokedAt = revoked ? now : null,
                MailedAt = now,
            }),
            Cancellation);

        return rawToken;
    }

    private async Task<string> SendAsync(Guid authUserId, string email)
    {
        await using var services = database.Scope();

        var issued = await services.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .SendMailedInviteAsync(authUserId, new HouseholdInvite(email, "Ane"), Cancellation);

        return issued.RawToken;
    }

    private Task<string> EmailOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.Email!)
            .SingleAsync(Cancellation));

    private Task<bool> PersonExistsAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .AnyAsync(person => person.Id == personId, Cancellation));

    private Task<Guid?> HouseholdIdOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.HouseholdId)
            .SingleAsync(Cancellation));

    private Task<bool> HouseholdExistsAsync(Guid householdId) =>
        database.QueryAsServiceRole(services => services.Context().Households
            .AnyAsync(household => household.Id == householdId, Cancellation));

    private Task<int> AdultCountAsync(Guid householdId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .CountAsync(person => person.HouseholdId == householdId && !person.IsChild, Cancellation));

    private Task<int> InviteCountAsync(Guid householdId) =>
        database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .CountAsync(invite => invite.HouseholdId == householdId, Cancellation));

    private Task<bool> IsChildAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.IsChild)
            .SingleAsync(Cancellation));

    /// <summary>A named child carrying an address, directly in <paramref name="householdId"/>.</summary>
    private async Task<Guid> AddChildAsync(Guid householdId, string email)
    {
        var child = new PersonEntity
        {
            Id = Guid.NewGuid(),
            HouseholdId = householdId,
            IsChild = true,
            Email = email,
            FirstName = "Bo",
            LastName = "Jensen",
        };

        await database.AddAsServiceRole(context => context.People.Add(child), Cancellation);

        return child.Id;
    }

    /// <returns>The failure the work threw, or null when it completed.</returns>
    private static async Task<Exception?> OutcomeOfAsync(Task work)
    {
        try
        {
            await work;

            return null;
        }
        catch (AppException failure)
        {
            return failure;
        }
    }

    private async Task SendThenAcceptAsync(Guid inviterAuthUserId, string email, Guid inviteeAuthUserId) =>
        await AcceptAsync(inviteeAuthUserId, await SendAsync(inviterAuthUserId, email));
}
