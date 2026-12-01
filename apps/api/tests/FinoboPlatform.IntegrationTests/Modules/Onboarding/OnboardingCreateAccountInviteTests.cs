using System.Globalization;
using System.Net;
using System.Text.Json;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary>
/// Signup with a live invite token. The no-token path is <c>OnboardingCreateAccountTests</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OnboardingCreateAccountInviteTests(PlatformDatabaseFixture database)
{
    private const string CreateAccountPath = "/onboarding/create-account";

    private const string ConfirmAccountPath = "/onboarding/confirm-account";

    /// <summary>The length the provider mails.</summary>
    private const string Code = "12345678";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_valid_token_attaches_to_the_invited_placeholder_and_the_email_stays_unique()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var inviter = await database.NewPersonAsync(Cancellation);
        await ProvisionAsync(host, inviter.PersonId);
        var (rawToken, invitedEmail, placeholderId) = await SeedLiveInviteAsync(host, inviter.AuthUserId);
        var phone = LiveOnboardingHost.NextPhone();

        using var confirmed = await RegisterAsync(host, phone, Body(phone, invitedEmail, rawToken));
        var body = await confirmed.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);

        using var payload = JsonDocument.Parse(body);
        var authUserId = payload.RootElement.GetProperty("user").GetProperty("id").GetGuid();

        // The invited placeholder, not a second row the signup left behind.
        Assert.Equal(placeholderId, await PersonIdByAuthUserAsync(authUserId));
        Assert.Equal(1, await PersonCountByEmailAsync(invitedEmail));
        Assert.Equal(1, await PersonCountByAuthUserAsync(authUserId));
    }

    [Fact]
    public async Task A_dead_token_is_a_bad_request_and_no_account_is_created()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();

        using var request = host.Proved(
            HttpMethod.Post, CreateAccountPath, phone, Body(phone, email, "not-a-live-invite-token"));
        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(host.Tenant.IssuedAccountId);
        Assert.Equal(0, await PersonCountByEmailAsync(email));
    }

    [Fact]
    public async Task An_invite_signup_survives_a_new_host_between_create_and_confirm()
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        Guid flowId;
        string invitedEmail;
        Guid placeholderId;
        var phone = LiveOnboardingHost.NextPhone();

        await using (var first = await LiveOnboardingHost.StartAsync(database))
        {
            await ProvisionAsync(first, inviter.PersonId);
            (var rawToken, invitedEmail, placeholderId) = await SeedLiveInviteAsync(first, inviter.AuthUserId);
            flowId = await StartAsync(first, phone, Body(phone, invitedEmail, rawToken));
        }

        await using var second = await LiveOnboardingHost.StartAsync(database);
        using var confirmed = await ConfirmAsync(second, phone, flowId);

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);
        Assert.Equal(placeholderId, await PersonIdByAuthUserAsync(second.Tenant.IssuedAccountId!.Value));
        Assert.Equal(1, await PersonCountByEmailAsync(invitedEmail));
        Assert.NotNull(await OnboardingCompletedAtAsync(placeholderId));
    }

    [Fact]
    public async Task An_invite_revoked_before_confirm_is_a_bad_request_and_the_login_is_rolled_back()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var inviter = await database.NewPersonAsync(Cancellation);
        await ProvisionAsync(host, inviter.PersonId);
        var (rawToken, invitedEmail, placeholderId) = await SeedLiveInviteAsync(host, inviter.AuthUserId);
        var phone = LiveOnboardingHost.NextPhone();
        var flowId = await StartAsync(host, phone, Body(phone, invitedEmail, rawToken));

        await RevokeAsync(host, inviter.AuthUserId);
        using var confirmed = await ConfirmAsync(host, phone, flowId);

        Assert.Equal(HttpStatusCode.BadRequest, confirmed.StatusCode);
        Assert.Contains(host.Tenant.IssuedAccountId!.Value, host.Tenant.Deleted);
        Assert.Null(await AuthUserIdOfPersonByEmailAsync(invitedEmail));
        Assert.Null(await OnboardingCompletedAtAsync(placeholderId));
    }

    [Fact]
    public async Task Signup_without_a_token_is_a_bad_request_when_the_email_is_on_a_revoked_invitee()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var inviter = await database.NewPersonAsync(Cancellation);
        await ProvisionAsync(host, inviter.PersonId);
        var (_, invitedEmail, placeholderId) = await SeedLiveInviteAsync(host, inviter.AuthUserId);
        await RevokeAsync(host, inviter.AuthUserId);
        var phone = LiveOnboardingHost.NextPhone();

        using var request = host.Proved(HttpMethod.Post, CreateAccountPath, phone, BodyWithoutToken(phone, invitedEmail));
        using var response = await host.Client.SendAsync(request, Cancellation);

        // The row sits in the inviter's household, so it is not an abandoned signup to take over.
        await AssertEmailAlreadyInUseAsync(response);
        Assert.Equal(placeholderId, await PersonIdByEmailAsync(invitedEmail));
        Assert.Null(await AuthUserIdOfPersonByEmailAsync(invitedEmail));
    }

    [Fact]
    public async Task A_blank_token_is_a_bad_request_and_no_account_is_created()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();

        using var request = host.Proved(HttpMethod.Post, CreateAccountPath, phone, Body(phone, email, "   "));
        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await PersonCountByEmailAsync(email));
    }

    [Fact]
    public async Task Signup_without_a_token_is_a_bad_request_when_the_email_is_on_a_live_invitee()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var inviter = await database.NewPersonAsync(Cancellation);
        await ProvisionAsync(host, inviter.PersonId);
        var (_, invitedEmail, placeholderId) = await SeedLiveInviteAsync(host, inviter.AuthUserId);
        var phone = LiveOnboardingHost.NextPhone();

        using var request = host.Proved(HttpMethod.Post, CreateAccountPath, phone, BodyWithoutToken(phone, invitedEmail));
        using var response = await host.Client.SendAsync(request, Cancellation);

        await AssertEmailAlreadyInUseAsync(response);
        Assert.Equal(1, await PersonCountByEmailAsync(invitedEmail));
        Assert.Equal(placeholderId, await PersonIdByEmailAsync(invitedEmail));
        Assert.Null(await AuthUserIdOfPersonByEmailAsync(invitedEmail));
    }

    [Fact]
    public async Task An_invite_revoked_before_confirm_is_refused_when_the_invited_person_has_no_household()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var (inviterAuthUserId, invitedEmail, phone, flowId) = await StartInviteeWithoutHouseholdAsync(host);

        await RevokeAsync(host, inviterAuthUserId);
        using var confirmed = await ConfirmAsync(host, phone, flowId);

        Assert.Equal(HttpStatusCode.BadRequest, confirmed.StatusCode);
        Assert.Null(await AuthUserIdOfPersonByEmailAsync(invitedEmail));
    }

    [Fact]
    public async Task Confirm_refuses_the_first_invitee_once_a_resend_to_another_address_replaced_the_invite()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var inviter = await database.NewPersonAsync(Cancellation);
        await ProvisionAsync(host, inviter.PersonId);
        var (firstToken, firstEmail, placeholderId) = await SeedLiveInviteAsync(host, inviter.AuthUserId);
        var phone = LiveOnboardingHost.NextPhone();
        var flowId = await StartAsync(host, phone, Body(phone, firstEmail, firstToken));

        await SeedLiveInviteAsync(host, inviter.AuthUserId);
        using var confirmed = await ConfirmAsync(host, phone, flowId);

        Assert.Equal(HttpStatusCode.BadRequest, confirmed.StatusCode);
        Assert.Null(await AuthUserIdOfPersonAsync(placeholderId));
    }

    [Fact(Skip = "BUG: with a token, the caller's own abandoned signup on the submitted address is refused, not replaced as documented")]
    public async Task A_token_signup_replaces_the_callers_abandoned_signup_on_the_address_it_submits()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var phone = LiveOnboardingHost.NextPhone();
        var email = LiveOnboardingHost.NextEmail();
        await StartAsync(host, phone, BodyWithoutToken(phone, email));
        var inviter = await database.NewPersonAsync(Cancellation);
        await ProvisionAsync(host, inviter.PersonId);
        var (rawToken, _, _) = await SeedLiveInviteAsync(host, inviter.AuthUserId);

        using var request = host.Proved(HttpMethod.Post, CreateAccountPath, phone, Body(phone, email, rawToken));
        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task A_live_invite_confirms_when_the_invited_person_has_no_household()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var (_, invitedEmail, phone, flowId) = await StartInviteeWithoutHouseholdAsync(host);

        using var confirmed = await ConfirmAsync(host, phone, flowId);

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);
        Assert.NotNull(await AuthUserIdOfPersonByEmailAsync(invitedEmail));
    }

    /// <summary>Both steps: create-account opens the flow, confirm-account redeems the mailed code.</summary>
    /// <returns>The confirm-account response, which the caller disposes.</returns>
    private static async Task<HttpResponseMessage> RegisterAsync(LiveOnboardingHost host, string phone, string body) =>
        await ConfirmAsync(host, phone, await StartAsync(host, phone, body));

    /// <summary>create-account alone.</summary>
    /// <returns>The flow id it opened.</returns>
    private static async Task<Guid> StartAsync(LiveOnboardingHost host, string phone, string body)
    {
        using var start = host.Proved(HttpMethod.Post, CreateAccountPath, phone, body);
        using var started = await host.Client.SendAsync(start, Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);

        using var payload = JsonDocument.Parse(await started.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.GetProperty("flowId").GetGuid();
    }

    /// <returns>The confirm-account response, which the caller disposes.</returns>
    private static async Task<HttpResponseMessage> ConfirmAsync(LiveOnboardingHost host, string phone, Guid flowId)
    {
        using var confirm = host.Proved(
            HttpMethod.Post,
            ConfirmAccountPath,
            phone,
            $$"""{"flowId":"{{flowId}}","code":"{{Code}}"}""");

        return await host.Client.SendAsync(confirm, Cancellation);
    }

    private static async Task AssertEmailAlreadyInUseAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal(
            OnboardingMessages.EmailAlreadyInUse,
            payload.RootElement.GetProperty("error").GetProperty("message").GetString());
    }

    private static async Task RevokeAsync(LiveOnboardingHost host, Guid inviterAuthUserId)
    {
        await using var scope = host.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .RevokeInviteAsync(inviterAuthUserId, Cancellation);
    }

    private static async Task ProvisionAsync(LiveOnboardingHost host, Guid personId)
    {
        await using var scope = host.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .CreateAsync(personId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);
    }

    /// <summary>Sends a real invite through the household port and reads back its raw token.</summary>
    private async Task<(string RawToken, string Email, Guid InvitedPersonId)> SeedLiveInviteAsync(
        LiveOnboardingHost host,
        Guid inviterAuthUserId,
        string? invitedEmail = null)
    {
        var email = invitedEmail ?? LiveOnboardingHost.NextEmail();

        await using var scope = host.Services.CreateAsyncScope();
        var issued = await scope.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .SendMailedInviteAsync(inviterAuthUserId, new HouseholdInvite(email, "Ane"), Cancellation);

        var invitedPersonId = await database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .Where(row => row.Id == issued.InviteId)
            .Select(row => row.InvitedPersonId)
            .SingleAsync(Cancellation));

        return (issued.RawToken, email, invitedPersonId);
    }

    private Task<DateTime?> OnboardingCompletedAtAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.OnboardingCompletedAt)
            .SingleAsync(Cancellation));

    private Task<int> PersonCountByEmailAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().People
            .CountAsync(person => person.Email == email, Cancellation));

    private Task<int> PersonCountByAuthUserAsync(Guid authUserId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .CountAsync(person => person.AuthUserId == authUserId, Cancellation));

    private Task<Guid> PersonIdByAuthUserAsync(Guid authUserId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.AuthUserId == authUserId)
            .Select(person => person.Id)
            .SingleAsync(Cancellation));

    private Task<Guid> PersonIdByEmailAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Email == email)
            .Select(person => person.Id)
            .SingleAsync(Cancellation));

    /// <summary>Invites a person who has no household and opens their create-account flow.</summary>
    private async Task<(Guid InviterAuthUserId, string InvitedEmail, string Phone, Guid FlowId)>
        StartInviteeWithoutHouseholdAsync(LiveOnboardingHost host)
    {
        var inviter = await database.NewPersonAsync(Cancellation);
        await ProvisionAsync(host, inviter.PersonId);
        var invitedEmail = await EmailOfAsync(await database.NewUnlinkedPersonAsync(Cancellation));
        var (rawToken, _, _) = await SeedLiveInviteAsync(host, inviter.AuthUserId, invitedEmail);
        var phone = LiveOnboardingHost.NextPhone();

        return (inviter.AuthUserId, invitedEmail, phone, await StartAsync(host, phone, Body(phone, invitedEmail, rawToken)));
    }

    private Task<string> EmailOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.Email!)
            .SingleAsync(Cancellation));

    private Task<Guid?> AuthUserIdOfPersonAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.AuthUserId)
            .SingleAsync(Cancellation));


    private Task<Guid?> AuthUserIdOfPersonByEmailAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Email == email)
            .Select(person => person.AuthUserId)
            .SingleAsync(Cancellation));

    /// <summary>One registration request, carrying the single loan every onboarding fixture needs.</summary>
    private static string Body(string phone, string email, string inviteToken) =>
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
                "firstName": "Ane", "lastName": "Nielsen", "email": "{{email}}",
                "phone": "{{phone}}",
                "consents": [{ "consentType": "customer_service_communication", "granted": true }]
              },
              "inviteToken": "{{inviteToken}}"
            }
            """);

    /// <summary>The same registration, with the invite token omitted.</summary>
    private static string BodyWithoutToken(string phone, string email) =>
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
                "firstName": "Ane", "lastName": "Nielsen", "email": "{{email}}",
                "phone": "{{phone}}",
                "consents": [{ "consentType": "customer_service_communication", "granted": true }]
              }
            }
            """);
}
