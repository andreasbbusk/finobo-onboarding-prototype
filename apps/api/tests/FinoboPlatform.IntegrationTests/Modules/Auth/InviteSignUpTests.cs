using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Auth;

/// <summary>
/// <c>POST /auth/signup/invite</c> then <c>POST /auth/signup/confirm</c> against real Postgres: the
/// login lands on the invited person, and accept then succeeds for them.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class InviteSignUpTests(PlatformDatabaseFixture database)
{
    private const string InviteSignUpPath = "/auth/signup/invite";

    private const string SignUpPath = "/auth/signup";

    private const string ConfirmPath = "/auth/signup/confirm";

    /// <summary>The length the provider mails.</summary>
    private const string Code = "12345678";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Confirming_puts_the_login_on_the_invited_person_and_adds_no_second_person()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var (rawToken, email, invitedPersonId) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail());

        var flowId = await StartAsync(host, InviteSignUpPath, InviteBody(rawToken));
        var (authUserId, _) = await ConfirmAsync(host, flowId);

        Assert.Equal(invitedPersonId, await PersonIdByAuthUserAsync(authUserId));
        Assert.Equal(1, await PersonCountByEmailAsync(email));
    }

    [Fact]
    public async Task Signup_saves_the_typed_last_name_on_the_invited_person()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var (rawToken, _, invitedPersonId) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail());

        await StartAsync(host, InviteSignUpPath, InviteBody(rawToken));

        Assert.Equal("Holm", await LastNameAsync(invitedPersonId));
    }

    [Fact]
    public async Task Answers_with_the_masked_address_and_never_the_address_itself()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var (rawToken, email, _) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail());

        using var response = await PostAsync(host, InviteSignUpPath, InviteBody(rawToken));
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        using var payload = JsonDocument.Parse(body);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(
            $"{email[0]}{new string('•', email.IndexOf('@', StringComparison.Ordinal) - 1)}@example.com",
            payload.RootElement.GetProperty("masked_email").GetString());
        Assert.DoesNotContain(email, body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Accept_answers_204_for_the_person_the_invite_signup_registered()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var (rawToken, _, _) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail());

        var flowId = await StartAsync(host, InviteSignUpPath, InviteBody(rawToken));
        var (_, accessToken) = await ConfirmAsync(host, flowId);

        using var accept = new HttpRequestMessage(HttpMethod.Post, "/household/invite/accept");
        accept.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");
        accept.Content = Json($$"""{"token":"{{rawToken}}"}""");
        using var accepted = await host.Client.SendAsync(accept, Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
    }

    [Fact]
    public async Task A_dead_token_and_an_invitee_with_a_login_get_the_same_400()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var revokedToken = await SeedRevokedInviteAsync(host);
        var (liveToken, email, _) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail());

        // The invite stays live until accept, so a second signup on it meets a person with a login.
        await ConfirmAsync(host, await StartAsync(host, InviteSignUpPath, InviteBody(liveToken)));

        using var dead = await PostAsync(host, InviteSignUpPath, InviteBody(revokedToken));
        using var hasLogin = await PostAsync(host, InviteSignUpPath, InviteBody(liveToken));
        var hasLoginBody = await hasLogin.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, dead.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, hasLogin.StatusCode);
        Assert.Equal(await dead.Content.ReadAsStringAsync(Cancellation), hasLoginBody);
        Assert.DoesNotContain(email, hasLoginBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Confirm_refuses_when_the_invite_was_revoked_after_signup_started()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var inviter = await NewInviterAsync(host);
        var (rawToken, email, invitedPersonId) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail(), inviter);
        var flowId = await StartAsync(host, InviteSignUpPath, InviteBody(rawToken));

        await using (var scope = host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IHouseholdRepository>()
                .RevokeInviteAsync(inviter, Cancellation);
        }

        using var confirmed = await PostAsync(
            host,
            ConfirmPath,
            $$"""{"flowId":"{{flowId}}","code":"{{Code}}"}""");
        using var payload = JsonDocument.Parse(await confirmed.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.BadRequest, confirmed.StatusCode);
        Assert.Equal(
            AuthModuleMessages.InvalidSignUpCode,
            payload.RootElement.GetProperty("error").GetProperty("message").GetString());
        Assert.Null(await AuthUserIdAsync(invitedPersonId));
        Assert.Equal(1, await PersonCountByEmailAsync(email));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_expired_or_accepted_invite_cannot_start_a_signup(bool expired)
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var (rawToken, _, invitedPersonId) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail());
        await EndInviteAsync(invitedPersonId, expired);

        using var response = await PostAsync(host, InviteSignUpPath, InviteBody(rawToken));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            AuthModuleMessages.InviteSignUpRefused,
            payload.RootElement.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task Confirm_refuses_the_first_invitee_once_a_resend_to_another_address_replaced_the_invite()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var inviter = await NewInviterAsync(host);
        var (firstToken, _, placeholderId) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail(), inviter);
        var flowId = await StartAsync(host, InviteSignUpPath, InviteBody(firstToken));

        var (_, _, secondInvitedPersonId) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail(), inviter);
        using var confirmed = await PostAsync(host, ConfirmPath, $$"""{"flowId":"{{flowId}}","code":"{{Code}}"}""");

        // The second invite names the same row, which is why the first flow still finds a live invite.
        Assert.Equal(placeholderId, secondInvitedPersonId);
        Assert.Equal(HttpStatusCode.BadRequest, confirmed.StatusCode);
        Assert.Null(await AuthUserIdAsync(placeholderId));
    }

    [Fact]
    public async Task A_plain_signup_still_confirms_after_someone_invited_and_revoked_its_address()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var email = LiveOnboardingHost.NextEmail();
        var flowId = await StartAsync(
            host,
            SignUpPath,
            $$"""{"email":"{{email}}","first_name":"Ane","last_name":"Nielsen"}""");
        var inviter = await NewInviterAsync(host);
        await SeedInviteAsync(host, email, inviter);
        await RevokeAsync(host, inviter);

        using var confirmed = await PostAsync(host, ConfirmPath, $$"""{"flowId":"{{flowId}}","code":"{{Code}}"}""");

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);
    }

    [Fact]
    public async Task Plain_signup_still_creates_its_own_person_and_confirm_links_it()
    {
        await using var host = await LiveOnboardingHost.StartAsync(database);
        var email = LiveOnboardingHost.NextEmail();

        var flowId = await StartAsync(
            host,
            SignUpPath,
            $$"""{"email":"{{email}}","first_name":"Ane","last_name":"Nielsen"}""");
        var (authUserId, _) = await ConfirmAsync(host, flowId);

        Assert.Equal(1, await PersonCountByEmailAsync(email));
        Assert.Equal(await PersonIdByEmailAsync(email), await PersonIdByAuthUserAsync(authUserId));
    }

    private static async Task<Guid> StartAsync(LiveOnboardingHost host, string path, string body)
    {
        using var started = await PostAsync(host, path, body);

        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);

        using var payload = JsonDocument.Parse(await started.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.GetProperty("flowId").GetGuid();
    }

    /// <returns>The new account's id and the access token its session carries.</returns>
    private static async Task<(Guid AuthUserId, string AccessToken)> ConfirmAsync(LiveOnboardingHost host, Guid flowId)
    {
        using var confirmed = await PostAsync(host, ConfirmPath, $$"""{"flowId":"{{flowId}}","code":"{{Code}}"}""");

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);

        using var payload = JsonDocument.Parse(await confirmed.Content.ReadAsStringAsync(Cancellation));
        var root = payload.RootElement;

        return (
            root.GetProperty("user").GetProperty("id").GetGuid(),
            root.GetProperty("session").GetProperty("accessToken").GetString()!);
    }

    /// <summary>A real invite from a fresh inviter, through the household port.</summary>
    private async Task<(string RawToken, string Email, Guid InvitedPersonId)> SeedInviteAsync(
        LiveOnboardingHost host,
        string email,
        Guid? inviterAuthUserId = null)
    {
        var inviter = inviterAuthUserId ?? await NewInviterAsync(host);

        await using var scope = host.Services.CreateAsyncScope();
        var issued = await scope.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .SendMailedInviteAsync(inviter, new HouseholdInvite(email, "Ane"), Cancellation);

        var invitedPersonId = await database.QueryAsServiceRole(services => services.Context().HouseholdInvites
            .Where(row => row.Id == issued.InviteId)
            .Select(row => row.InvitedPersonId)
            .SingleAsync(Cancellation));

        return (issued.RawToken, email, invitedPersonId);
    }

    private async Task<string> SeedRevokedInviteAsync(LiveOnboardingHost host)
    {
        var inviter = await NewInviterAsync(host);
        var (rawToken, _, _) = await SeedInviteAsync(host, LiveOnboardingHost.NextEmail(), inviter);

        await RevokeAsync(host, inviter);

        return rawToken;
    }

    private static async Task RevokeAsync(LiveOnboardingHost host, Guid inviterAuthUserId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .RevokeInviteAsync(inviterAuthUserId, Cancellation);
    }

    /// <summary>Ends the live invite naming <paramref name="invitedPersonId"/>, by expiry or by acceptance.</summary>
    private Task EndInviteAsync(Guid invitedPersonId, bool expired)
    {
        var now = DateTime.UtcNow;

        return expired
            ? database.ModifyAsServiceRole(
                context => context.HouseholdInvites
                    .Where(row => row.InvitedPersonId == invitedPersonId)
                    .ExecuteUpdateAsync(
                        set => set
                            .SetProperty(row => row.CreatedAt, now.AddDays(-2))
                            .SetProperty(row => row.ExpiresAt, now.AddMinutes(-1)),
                        Cancellation),
                Cancellation)
            : database.ModifyAsServiceRole(
                context => context.HouseholdInvites
                    .Where(row => row.InvitedPersonId == invitedPersonId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.AcceptedAt, now), Cancellation),
                Cancellation);
    }

    private async Task<Guid> NewInviterAsync(LiveOnboardingHost host)
    {
        var inviter = await database.NewPersonAsync(Cancellation);

        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IHouseholdRepository>()
            .CreateAsync(inviter.PersonId, adults: 1, children: 0, HouseholdEconomy.None, Cancellation);

        return inviter.AuthUserId;
    }

    private static async Task<HttpResponseMessage> PostAsync(LiveOnboardingHost host, string path, string body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = Json(body) };

        return await host.Client.SendAsync(request, Cancellation);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static string InviteBody(string rawToken) => $$"""{"inviteToken":"{{rawToken}}","last_name":"Holm"}""";

    private Task<int> PersonCountByEmailAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().People
            .CountAsync(person => person.Email == email, Cancellation));

    private Task<Guid> PersonIdByEmailAsync(string email) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Email == email)
            .Select(person => person.Id)
            .SingleAsync(Cancellation));

    private Task<Guid?> AuthUserIdAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.AuthUserId)
            .SingleAsync(Cancellation));

    private Task<string?> LastNameAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.Id == personId)
            .Select(person => person.LastName)
            .SingleAsync(Cancellation));

    private Task<Guid> PersonIdByAuthUserAsync(Guid authUserId) =>
        database.QueryAsServiceRole(services => services.Context().People
            .Where(person => person.AuthUserId == authUserId)
            .Select(person => person.Id)
            .SingleAsync(Cancellation));
}
