using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Email;
using FinoboPlatform.Infrastructure.Persistence.People;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using PersonEntity = FinoboPlatform.Infrastructure.Persistence.Entities.Person;

namespace FinoboPlatform.IntegrationTests.Modules.Household;

/// <summary>Tests send and revoke of a household invite.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdInviteSendTests(PlatformDatabaseFixture database)
{
    private const string CreateAccountPath = "/onboarding/create-account";

    private const string ConfirmAccountPath = "/onboarding/confirm-account";

    private const string InvitePath = "/household/invite";

    private const string HouseholdPath = "/household";

    private static readonly Uri InviteLandingUrl = new("https://app.finobo.test/household/invite");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sending_an_invite_is_the_live_invite_on_get()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var accessToken = await RegisterAndSignInAsync(host);
        var invitedEmail = LiveOnboardingHost.NextEmail();

        using var sent = await SendInviteAsync(host, accessToken, invitedEmail);
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        var invite = await InviteOnGetAsync(host, accessToken);

        Assert.Equal(invitedEmail, invite?.GetProperty("email").GetString());
    }

    [Fact]
    public async Task An_expired_invite_is_absent_on_get()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var personId = await RegisterAsync(host);
        var accessToken = await SignInAsync(personId);
        var householdId = await HouseholdIdOfAsync(personId);

        using var sent = await SendInviteAsync(host, accessToken, LiveOnboardingHost.NextEmail());
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        await ExpireHouseholdInviteAsync(householdId);

        Assert.Null(await InviteOnGetAsync(host, accessToken));
    }

    [Fact]
    public async Task Revoking_clears_the_live_invite()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var accessToken = await RegisterAndSignInAsync(host);

        using var sent = await SendInviteAsync(host, accessToken, LiveOnboardingHost.NextEmail());
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        using var revoked = await RevokeInviteAsync(host, accessToken);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);

        Assert.Null(await InviteOnGetAsync(host, accessToken));
    }

    [Fact]
    public async Task Revoking_with_no_live_invite_is_still_204()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var accessToken = await RegisterAndSignInAsync(host);

        using var revoked = await RevokeInviteAsync(host, accessToken);

        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
    }

    [Fact]
    public async Task A_second_send_to_the_same_email_replaces_the_live_invite_without_a_second_person()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var personId = await RegisterAsync(host);
        var accessToken = await SignInAsync(personId);
        var invitedEmail = LiveOnboardingHost.NextEmail();
        var householdId = await HouseholdIdOfAsync(personId);

        using var first = await SendInviteAsync(host, accessToken, invitedEmail);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        using var second = await SendInviteAsync(host, accessToken, invitedEmail);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);

        Assert.Equal(1, await PersonCountByEmailAsync(invitedEmail));
        Assert.Equal(2, await InviteRowCountAsync(householdId));
        Assert.Equal(1, await LiveInviteRowCountAsync(householdId));
    }

    [Fact]
    public async Task An_existing_person_elsewhere_is_reused_verbatim()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var accessToken = await RegisterAndSignInAsync(host);
        var elsewhere = await database.NewPersonAsync(Cancellation);
        await SetNamesAsync(elsewhere.PersonId, "Grace", "Hopper");
        var elsewhereEmail = await EmailOfAsync(elsewhere.PersonId);

        using var sent = await SendInviteAsync(host, accessToken, elsewhereEmail);
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        Assert.Equal(1, await PersonCountByEmailAsync(elsewhereEmail));
        Assert.Equal(elsewhere.PersonId, await LiveInvitedPersonIdOfAsync(elsewhereEmail));

        var names = await NamesOfAsync(elsewhere.PersonId);
        Assert.Equal("Grace", names.FirstName);
        Assert.Equal("Hopper", names.LastName);
    }

    [Fact]
    public async Task A_placeholder_partner_is_filled_rather_than_adding_a_third_adult()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var personId = await RegisterAsync(host);
        var accessToken = await SignInAsync(personId);
        var householdId = await HouseholdIdOfAsync(personId);

        using var linked = await LinkPlaceholderAdultAsync(host, accessToken);
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);

        var placeholderId = await PlaceholderAdultIdOfAsync(householdId, personId);
        var invitedEmail = LiveOnboardingHost.NextEmail();

        using var sent = await SendInviteAsync(host, accessToken, invitedEmail);
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        Assert.Equal(2, await AdultRowCountAsync(householdId));
        Assert.Equal(placeholderId, await LiveInvitedPersonIdOfAsync(invitedEmail));

        var filled = await NamesOfAsync(placeholderId);
        Assert.Equal(invitedEmail, filled.Email);
        Assert.Equal("Ane", filled.FirstName);
        Assert.Null(filled.LastName);
    }

    [Fact]
    public async Task An_existing_person_is_reused_when_the_email_differs_only_in_case()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var accessToken = await RegisterAndSignInAsync(host);
        var elsewhere = await database.NewPersonAsync(Cancellation);
        var elsewhereEmail = await EmailOfAsync(elsewhere.PersonId);

        using var sent = await SendInviteAsync(host, accessToken, OtherCase(elsewhereEmail));

        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);
        Assert.Equal(1, await PersonCountIgnoringCaseAsync(elsewhereEmail));
        Assert.Equal(elsewhere.PersonId, await LiveInvitedPersonIdIgnoringCaseAsync(elsewhereEmail));
    }

    [Fact]
    public async Task Inviting_the_callers_own_email_in_another_case_is_a_bad_request()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var email = LiveOnboardingHost.NextEmail();
        var accessToken = await RegisterAndSignInAsync(host, email);

        using var response = await SendInviteAsync(host, accessToken, OtherCase(email));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HouseholdMessages.InviteOwnEmailNotAllowed, await ErrorMessageOfAsync(response));
    }

    [Fact]
    public async Task Inviting_the_logged_in_partners_email_is_a_bad_request()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var personId = await RegisterAsync(host);
        var accessToken = await SignInAsync(personId);
        var householdId = await HouseholdIdOfAsync(personId);
        var (_, partnerEmail) = await LinkLoggedInPartnerAsync(householdId);

        using var response = await SendInviteAsync(host, accessToken, partnerEmail);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HouseholdMessages.InvitePartnersEmailNotAllowed, await ErrorMessageOfAsync(response));
    }

    [Fact]
    public async Task Two_logged_in_adults_already_refuses_a_third_invite()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var personId = await RegisterAsync(host);
        var accessToken = await SignInAsync(personId);
        var householdId = await HouseholdIdOfAsync(personId);
        await LinkLoggedInPartnerAsync(householdId);

        using var response = await SendInviteAsync(host, accessToken, LiveOnboardingHost.NextEmail());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HouseholdMessages.HouseholdAlreadyHasTwoLoggedInAdults, await ErrorMessageOfAsync(response));
    }

    [Fact]
    public async Task Two_concurrent_sends_leave_one_live_invite_and_one_invited_adult()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        var householdId = await ProvisionAsync(inviter.PersonId);

        await Task.WhenAll(
            SendThroughPortAsync(inviter.AuthUserId, LiveOnboardingHost.NextEmail()),
            SendThroughPortAsync(inviter.AuthUserId, LiveOnboardingHost.NextEmail()));

        Assert.Equal(1, await LiveInviteRowCountAsync(householdId));
        Assert.Equal(2, await AdultRowCountAsync(householdId));
    }

    [Fact]
    public async Task A_missing_web_app_url_does_not_revoke_the_live_invite()
    {
        var live = await LiveInviteAsync();

        await using var services = database.Scope();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SendingService(services.ServiceProvider, inviteLandingUrl: null).CreateAsync(
                live.AuthUserId,
                new HouseholdInvite(LiveOnboardingHost.NextEmail(), "Ane"),
                Cancellation));

        Assert.Contains("Auth:WebAppUrl", error.Message, StringComparison.Ordinal);
        await AssertInviteUntouchedAsync(live);
    }

    [Fact]
    public async Task A_failed_invite_mail_deletes_the_new_invite_and_keeps_the_live_one()
    {
        var live = await LiveInviteAsync();

        await using var services = database.Scope();
        var error = await Assert.ThrowsAsync<InternalErrorException>(() =>
            SendingService(services.ServiceProvider, InviteLandingUrl).CreateAsync(
                live.AuthUserId,
                new HouseholdInvite(LiveOnboardingHost.NextEmail(), "Ane"),
                Cancellation));

        Assert.Equal(HouseholdMessages.SendInviteMailFailed, error.Message);
        await AssertInviteUntouchedAsync(live);
    }

    [Fact]
    public async Task A_failed_first_invite_mail_leaves_no_invite_and_no_placeholder_adult()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        await SetNamesAsync(inviter.PersonId, "Bjarne", "Nielsen");
        var householdId = await ProvisionAsync(inviter.PersonId);

        await using var services = database.Scope();
        await Assert.ThrowsAsync<InternalErrorException>(() =>
            SendingService(services.ServiceProvider, InviteLandingUrl).CreateAsync(
                inviter.AuthUserId,
                new HouseholdInvite(LiveOnboardingHost.NextEmail(), "Ane"),
                Cancellation));

        Assert.Equal(0, await InviteRowCountAsync(householdId));
        Assert.Equal(1, await AdultRowCountAsync(householdId));
    }

    [Fact]
    public async Task A_failed_write_after_a_delivered_mail_keeps_the_mailed_row_and_the_live_invite()
    {
        var live = await LiveInviteAsync();
        var invitedEmail = LiveOnboardingHost.NextEmail();

        // Taking the invited address makes the second transaction refuse it as the caller's own.
        var email = new DeliveredAfter(() => SetEmailAsync(live.InviterPersonId, invitedEmail));

        await using var services = database.Scope();
        var error = await Assert.ThrowsAsync<BadRequestException>(() =>
            SendingService(services.ServiceProvider, InviteLandingUrl, email).CreateAsync(
                live.AuthUserId,
                new HouseholdInvite(invitedEmail, "Ane"),
                Cancellation));

        Assert.Equal(HouseholdMessages.InviteOwnEmailNotAllowed, error.Message);
        Assert.Equal(2, await InviteRowCountAsync(live.HouseholdId));
        Assert.Equal(1, await UnmailedInviteRowCountAsync(live.HouseholdId));
        Assert.Equal(1, await LiveInviteRowCountAsync(live.HouseholdId));
        Assert.Equal(live.TokenHash, await LiveInviteTokenHashAsync(live.HouseholdId));
        Assert.Equal(live.InvitedEmail, await InviteEmailOnGetAsync(services.ServiceProvider, live.AuthUserId));
    }

    [Fact]
    public async Task Sending_or_revoking_without_a_household_is_not_found()
    {
        var caller = await database.NewPersonAsync(Cancellation);

        await Assert.ThrowsAsync<NotFoundException>(
            () => SendThroughPortAsync(caller.AuthUserId, LiveOnboardingHost.NextEmail()));
        await Assert.ThrowsAsync<NotFoundException>(() => RevokeThroughPortAsync(caller.AuthUserId));
    }

    [Fact(Skip = "BUG: revoke never checks the caller is an adult, so a signed-in child revokes the parents' invite")]
    public async Task A_signed_in_child_cannot_revoke_the_households_invite()
    {
        var parent = await database.NewPersonAsync(Cancellation);
        var householdId = await ProvisionAsync(parent.PersonId);
        await SendThroughPortAsync(parent.AuthUserId, LiveOnboardingHost.NextEmail());
        var childLogin = await AddLoggedInChildAsync(householdId);

        try
        {
            await RevokeThroughPortAsync(childLogin);
        }
        catch (AppException)
        {
            // A refusal of any 4xx kind is the fix; the assertion below is the invariant.
        }

        Assert.Equal(1, await LiveInviteRowCountAsync(householdId));
    }

    /// <summary>Registers an account and signs in as it, in one call.</summary>
    private async Task<string> RegisterAndSignInAsync(LiveOnboardingHost host, string? email = null)
    {
        var personId = await RegisterAsync(host, email);

        return await SignInAsync(personId);
    }

    /// <summary>Walks both registration steps and answers with the person they left behind.</summary>
    private async Task<Guid> RegisterAsync(LiveOnboardingHost host, string? email = null)
    {
        var phone = LiveOnboardingHost.NextPhone();
        using var start = host.Proved(
            HttpMethod.Post,
            CreateAccountPath,
            phone,
            Body(phone, email ?? LiveOnboardingHost.NextEmail()));
        using var started = await host.Client.SendAsync(start, Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);

        using var payload = JsonDocument.Parse(await started.Content.ReadAsStringAsync(Cancellation));
        var flowId = payload.RootElement.GetProperty("flowId").GetGuid();
        var personId = await database.QueryAsServiceRole(services => services.Context().AuthFlows
            .AsNoTracking()
            .Where(flow => flow.Id == flowId)
            .Select(flow => flow.PersonId)
            .SingleAsync(Cancellation));

        using var confirm = host.Proved(
            HttpMethod.Post,
            ConfirmAccountPath,
            phone,
            $$"""{"flowId":"{{flowId}}","code":"12345678"}""");
        using var confirmed = await host.Client.SendAsync(confirm, Cancellation);

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);

        return personId;
    }

    /// <summary>A harness-tenant token for the registered account.</summary>
    private async Task<string> SignInAsync(Guid personId)
    {
        var account = await database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => new { person.AuthUserId, person.Email })
            .SingleAsync(Cancellation));

        return HarnessTenant.TokenFor(account.AuthUserId!.Value, account.Email);
    }

    /// <summary>Links a second adult into the household.</summary>
    private async Task<(Guid PersonId, string Email)> LinkLoggedInPartnerAsync(Guid householdId)
    {
        var partner = await database.NewPersonAsync(Cancellation);

        await database.ModifyAsServiceRole(
            context => context.People
                .Where(person => person.Id == partner.PersonId)
                .ExecuteUpdateAsync(set => set.SetProperty(person => person.HouseholdId, householdId), Cancellation),
            Cancellation);

        return (partner.PersonId, await EmailOfAsync(partner.PersonId));
    }

    private async Task<Guid> ProvisionAsync(Guid personId)
    {
        await using var services = database.Scope();

        return await services.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .CreateAsync(personId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);
    }

    /// <summary>A live invite written through the repository, before the service is asked to replace it.</summary>
    private async Task<LiveInvite> LiveInviteAsync()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        await SetNamesAsync(inviter.PersonId, "Bjarne", "Nielsen");
        var householdId = await ProvisionAsync(inviter.PersonId);
        var invitedEmail = LiveOnboardingHost.NextEmail();
        await SendThroughPortAsync(inviter.AuthUserId, invitedEmail);

        return new LiveInvite(
            inviter.AuthUserId,
            inviter.PersonId,
            householdId,
            invitedEmail,
            await LiveInviteTokenHashAsync(householdId));
    }

    /// <summary>Without <paramref name="email"/>, mail never delivers, so a missing URL stays an <see cref="InvalidOperationException"/>.</summary>
    private static HouseholdService SendingService(IServiceProvider services, Uri? inviteLandingUrl, IEmailClient? email = null) =>
        new(
            services.GetRequiredService<IHouseholdRepository>(),
            email ?? new UnconfiguredEmailClient(NullLogger<UnconfiguredEmailClient>.Instance),
            new PlusAddressPolicy(PlusAddressMode.RefuseAll),
            inviteLandingUrl);

    /// <summary>The one invite row is still the one that was live before the failed send, to the same person.</summary>
    private async Task AssertInviteUntouchedAsync(LiveInvite live)
    {
        Assert.Equal(1, await InviteRowCountAsync(live.HouseholdId));
        Assert.Equal(1, await LiveInviteRowCountAsync(live.HouseholdId));
        Assert.Equal(live.TokenHash, await LiveInviteTokenHashAsync(live.HouseholdId));

        await using var services = database.Scope();
        Assert.Equal(live.InvitedEmail, await InviteEmailOnGetAsync(services.ServiceProvider, live.AuthUserId));
    }

    /// <summary>The invite email the household read answers with.</summary>
    private static async Task<string?> InviteEmailOnGetAsync(IServiceProvider services, Guid authUserId)
    {
        var household = await services.GetRequiredService<IHouseholdRepository>()
            .FindHouseholdAsync(authUserId, Cancellation);

        return household?.Invite?.Email;
    }

    private Task SetEmailAsync(Guid personId, string email) =>
        database.ModifyAsServiceRole(
            context => context.People
                .Where(person => person.Id == personId)
                .ExecuteUpdateAsync(set => set.SetProperty(person => person.Email, email), Cancellation),
            Cancellation);

    /// <summary>The token hash of the household's one live invite.</summary>
    private Task<string> LiveInviteTokenHashAsync(Guid householdId) =>
        database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .Where(row => row.HouseholdId == householdId && row.MailedAt != null && row.AcceptedAt == null && row.RevokedAt == null)
            .Select(row => row.TokenHash)
            .SingleAsync(Cancellation));

    private async Task SendThroughPortAsync(Guid authUserId, string email)
    {
        await using var services = database.Scope();

        await services.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .SendMailedInviteAsync(authUserId, new HouseholdInvite(email, "Ane"), Cancellation);
    }

    private async Task RevokeThroughPortAsync(Guid authUserId)
    {
        await using var services = database.Scope();

        await services.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .RevokeInviteAsync(authUserId, Cancellation);
    }

    /// <returns>The child's account id.</returns>
    private async Task<Guid> AddLoggedInChildAsync(Guid householdId)
    {
        var child = new PersonEntity { Id = Guid.NewGuid(), HouseholdId = householdId, IsChild = true };
        var childLogin = Guid.NewGuid();

        await database.AddAsServiceRole(context => context.People.Add(child), Cancellation);
        await database.LinkAsync(child.Id, childLogin, Cancellation);

        return childLogin;
    }

    private Task<string> EmailOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.Email!)
            .SingleAsync(Cancellation));

    private Task<Guid> HouseholdIdOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.HouseholdId!.Value)
            .SingleAsync(Cancellation));

    private Task<int> PersonCountByEmailAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().People
            .CountAsync(person => person.Email == email, Cancellation));

    private Task<int> InviteRowCountAsync(Guid householdId) =>
        database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .CountAsync(row => row.HouseholdId == householdId, Cancellation));

    private Task<int> LiveInviteRowCountAsync(Guid householdId) =>
        database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .CountAsync(
                row => row.HouseholdId == householdId && row.MailedAt != null && row.AcceptedAt == null && row.RevokedAt == null,
                Cancellation));

    private Task<int> UnmailedInviteRowCountAsync(Guid householdId) =>
        database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .CountAsync(row => row.HouseholdId == householdId && row.MailedAt == null, Cancellation));

    private Task<int> AdultRowCountAsync(Guid householdId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .CountAsync(row => row.HouseholdId == householdId && !row.IsChild, Cancellation));

    private Task<Guid> PlaceholderAdultIdOfAsync(Guid householdId, Guid callerPersonId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.HouseholdId == householdId && person.Id != callerPersonId && !person.IsChild)
            .Select(person => person.Id)
            .SingleAsync(Cancellation));

    private Task<Guid> LiveInvitedPersonIdOfAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .Where(row => row.MailedAt != null && row.AcceptedAt == null && row.RevokedAt == null && row.InvitedPerson.Email == email)
            .Select(row => row.InvitedPersonId)
            .SingleAsync(Cancellation));

    private Task<int> PersonCountIgnoringCaseAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().People
            .CountAsync(PersonEmailMatch.SameAs(email), Cancellation));

    private async Task<Guid> LiveInvitedPersonIdIgnoringCaseAsync(string email)
    {
        var personId = await database.QueryAsServiceRole(services => services.Context().People
            .Where(PersonEmailMatch.SameAs(email))
            .Select(person => person.Id)
            .SingleAsync(Cancellation));

        return await database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .Where(row => row.MailedAt != null && row.AcceptedAt == null && row.RevokedAt == null && row.InvitedPersonId == personId)
            .Select(row => row.InvitedPersonId)
            .SingleAsync(Cancellation));
    }

    /// <summary>Shifts one letter so the address still validates and no longer matches with a case-sensitive compare.</summary>
    private static string OtherCase(string email)
    {
        var chars = email.ToCharArray();

        for (var index = 0; index < chars.Length; index++)
        {
            if (!char.IsLetter(chars[index]))
            {
                continue;
            }

            chars[index] = char.IsUpper(chars[index])
                ? char.ToLowerInvariant(chars[index])
                : char.ToUpperInvariant(chars[index]);

            return new string(chars);
        }

        throw new InvalidOperationException("The fixture email has no letter to shift.");
    }

    private async Task<(string? FirstName, string? LastName, string? Email)> NamesOfAsync(Guid personId)
    {
        var row = await database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => new { person.FirstName, person.LastName, person.Email })
            .SingleAsync(Cancellation));

        return (row.FirstName, row.LastName, row.Email);
    }

    private Task ExpireHouseholdInviteAsync(Guid householdId)
    {
        // expires_at cannot be earlier than created_at.
        var created = DateTime.UtcNow.AddDays(-2);

        return database.ModifyAsServiceRole(
            context => context.HouseholdInvites
                .Where(row => row.HouseholdId == householdId)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(row => row.CreatedAt, created)
                        .SetProperty(row => row.ExpiresAt, created.Add(HouseholdFieldRules.InviteTtl)),
                    Cancellation),
            Cancellation);
    }

    private Task SetNamesAsync(Guid personId, string firstName, string lastName) =>
        database.ModifyAsServiceRole(
            context => context.People
                .Where(person => person.Id == personId)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(person => person.FirstName, firstName)
                        .SetProperty(person => person.LastName, lastName),
                    Cancellation),
            Cancellation);

    private static Task<HttpResponseMessage> LinkPlaceholderAdultAsync(LiveOnboardingHost host, string accessToken)
    {
        var request = Authenticated(HttpMethod.Post, "/household/link", accessToken);
        request.Content = new StringContent("""{"is_child":false}""", Encoding.UTF8, "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }

    private static async Task<string> ErrorMessageOfAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        using var payload = JsonDocument.Parse(body);

        return payload.RootElement.GetProperty("error").GetProperty("message").GetString()!;
    }

    private static Task<HttpResponseMessage> SendInviteAsync(LiveOnboardingHost host, string accessToken, string email)
    {
        var request = Authenticated(HttpMethod.Post, InvitePath, accessToken);
        request.Content = new StringContent(
            $$"""{"email":"{{email}}","first_name":"Ane"}""",
            Encoding.UTF8,
            "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }

    private static Task<HttpResponseMessage> RevokeInviteAsync(LiveOnboardingHost host, string accessToken) =>
        host.Client.SendAsync(Authenticated(HttpMethod.Delete, InvitePath, accessToken), Cancellation);

    /// <summary>The live invite on <c>GET /household</c>, or null.</summary>
    private static async Task<JsonElement?> InviteOnGetAsync(LiveOnboardingHost host, string accessToken)
    {
        using var response = await host.Client.SendAsync(
            Authenticated(HttpMethod.Get, HouseholdPath, accessToken),
            Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = JsonDocument.Parse(body);
        var invite = payload.RootElement.GetProperty("invite");

        return invite.ValueKind == JsonValueKind.Null ? null : invite.Clone();
    }

    private static HttpRequestMessage Authenticated(HttpMethod method, string path, string accessToken)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");

        return request;
    }

    /// <summary>One registration request, carrying the single loan every onboarding fixture needs.</summary>
    private static string Body(string phone, string email) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $$"""
            {
              "property": {
                "address": "Njalsgade 21", "zipCode": 2300, "city": "København S",
                "propertyType": "Ejerlejlighed", "squareMeters": 95,
                "estimatedValue": 3500000, "estimatedValueSignal": "last_sale", "bbrNumber": "BBR-12345678"
              },
              "goals": [{ "kind": "renovation" }],
              "loans": [{
                "category": "realkredit", "remainingDebt": 2500000, "interestRate": 4.5,
                "remainingTermYears": 25, "rateType": "fast", "repayment": "afdrag"
              }],
              "contact": {
                "firstName": "Test", "lastName": "Bruger", "email": "{{email}}",
                "phone": "{{phone}}",
                "consents": [{ "consentType": "customer_service_communication", "granted": true }]
              }
            }
            """);

    /// <summary>A household with one live invite, as <see cref="LiveInviteAsync"/> left it.</summary>
    private sealed record LiveInvite(
        Guid AuthUserId,
        Guid InviterPersonId,
        Guid HouseholdId,
        string InvitedEmail,
        string TokenHash);

    /// <summary>Delivers every mail, after running <paramref name="whileSending"/>.</summary>
    private sealed class DeliveredAfter(Func<Task> whileSending) : IEmailClient
    {
        public async Task<EmailDelivery> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            await whileSending();

            return EmailDelivery.Sent;
        }
    }
}
