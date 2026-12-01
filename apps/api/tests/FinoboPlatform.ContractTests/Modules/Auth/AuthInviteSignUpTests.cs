using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Auth;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Auth;

/// <summary><c>POST /auth/signup/invite</c> at the wire; the invite store and the tenant are scripted.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthInviteSignUpTests
{
    private const string Path = "/auth/signup/invite";

    private const string MaskedInviteeEmail = "a••••••@gmail.com";

    private static readonly string LiveBody = Body(AuthApiHost.LiveInviteToken);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Answers_202_with_the_flow_id_and_the_masked_address_only()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await SendAsync(host, LiveBody);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var body = payload.RootElement;

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(["flowId", "masked_email"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(host.Emails.Registrations.Flow?.Id, body.GetProperty("flowId").GetGuid());
        Assert.Equal(MaskedInviteeEmail, body.GetProperty("masked_email").GetString());
    }

    [Fact]
    public async Task Publishes_no_location_header_and_never_the_full_address()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await SendAsync(host, LiveBody);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Null(response.Headers.Location);
        Assert.DoesNotContain(AuthApiHost.InviteeEmail, body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Opens_an_invite_signup_on_the_invited_person_and_creates_no_person()
    {
        await using var host = await AuthApiHost.StartAsync();

        await SendAsync(host, LiveBody);

        var flow = host.Emails.Registrations.Flow;
        Assert.NotNull(flow);
        Assert.Equal(SignUpFlowKind.InviteSignUp, flow.Kind);
        Assert.Equal(AuthApiHost.InviteePersonId, flow.PersonId);
        Assert.Equal(AuthApiHost.InviteeEmail, flow.Address);
        Assert.Empty(host.People.Provisioner.Created);
    }

    [Fact]
    public async Task Mails_the_code_to_the_invited_address()
    {
        await using var host = await AuthApiHost.StartAsync();

        await SendAsync(host, LiveBody);

        Assert.Equal(
            [ScriptedNativeAuthentication.SignUpStartStep, "signup-challenge"],
            host.Identity.Steps);
        Assert.Contains(
            $"username={Uri.EscapeDataString(AuthApiHost.InviteeEmail)}",
            host.Identity.Bodies[0],
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saves_the_typed_last_name_on_the_invited_person_and_registers_with_it()
    {
        await using var host = await AuthApiHost.StartAsync();

        await SendAsync(host, LiveBody);

        Assert.Equal("Holm", host.Emails.Registrations.LastName);
        Assert.Contains("Holm", Uri.UnescapeDataString(host.Identity.Bodies[0]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_plain_confirm_links_the_account_to_the_invited_person()
    {
        await using var host = await AuthApiHost.StartAsync();
        await SendAsync(host, LiveBody);
        var flowId = host.Emails.Registrations.Flow!.Id;

        using var confirmed = await host.Client.SendAsync(
            AuthApiHost.Anonymous(HttpMethod.Post, "/auth/signup/confirm", $$"""{"flowId":"{{flowId}}","code":"12345678"}"""),
            Cancellation);

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);
        Assert.Equal([(AuthApiHost.InviteePersonId, AuthApiHost.CallerId)], host.People.Provisioner.Linked);
    }

    [Fact]
    public async Task A_dead_token_and_an_invitee_with_a_login_get_the_same_400()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var deadToken = await SendAsync(host, Body("not-a-live-invite-token"));
        host.People.Invitees.Invitee = host.People.Invitees.Invitee! with { HasLogin = true };
        using var hasLogin = await SendAsync(host, LiveBody);

        var deadBody = await deadToken.Content.ReadAsStringAsync(Cancellation);
        var hasLoginBody = await hasLogin.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, deadToken.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, hasLogin.StatusCode);
        Assert.Equal(deadBody, hasLoginBody);
        Assert.Contains(AuthModuleMessages.InviteSignUpRefused, deadBody, StringComparison.Ordinal);
        Assert.DoesNotContain(AuthApiHost.InviteeEmail, hasLoginBody, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(host.Identity.Steps);
        Assert.Null(host.Emails.Registrations.Flow);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Accepted), MemberType = typeof(PlusAddressCases))]
    public async Task Opens_a_signup_for_an_invited_address_the_policy_accepts(string environment, string address)
    {
        await using var host = await AuthApiHost.StartAsync(environment);
        host.People.Invitees.Invitee = host.People.Invitees.Invitee! with { Email = address };

        using var response = await SendAsync(host, LiveBody);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(address, host.Emails.Registrations.Flow?.Address);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Refused), MemberType = typeof(PlusAddressCases))]
    public async Task Refuses_an_invited_plus_address_before_the_flow_or_the_tenant(string environment, string address)
    {
        await using var host = await AuthApiHost.StartAsync(environment);
        host.People.Invitees.Invitee = host.People.Invitees.Invitee! with { Email = address };

        using var response = await SendAsync(host, LiveBody);

        await PlusAddressCases.AssertRefusedAsync(response, environment);
        Assert.Null(host.Emails.Registrations.Flow);
        Assert.Empty(host.Identity.Steps);
    }

    [Theory]
    [InlineData("no token at all", "{}")]
    [InlineData("a blank token", """{"inviteToken":"   ","last_name":"Holm"}""")]
    [InlineData("no last name", """{"inviteToken":"a-live-invite-token"}""")]
    [InlineData("a blank last name", """{"inviteToken":"a-live-invite-token","last_name":"   "}""")]
    public async Task Refuses_a_body_the_contract_refuses(string _, string body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await SendAsync(host, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Identity.Steps);
    }

    [Fact]
    public async Task Logs_nothing_that_carries_the_full_address()
    {
        var logs = new CapturingLoggerProvider();
        await using var host = await AuthApiHost.StartAsync(Environments.Staging, logs);

        await SendAsync(host, LiveBody);

        Assert.NotEmpty(logs.Records);
        Assert.DoesNotContain(
            logs.Records,
            record => record.Message.Contains(AuthApiHost.InviteeEmail, StringComparison.OrdinalIgnoreCase)
                || record.Fields.Values.Any(value =>
                    value?.ToString()?.Contains(AuthApiHost.InviteeEmail, StringComparison.OrdinalIgnoreCase) == true));
    }

    private static string Body(string inviteToken) => $$"""{"inviteToken":"{{inviteToken}}","last_name":"Holm"}""";

    private static Task<HttpResponseMessage> SendAsync(AuthApiHost host, string body) =>
        host.Client.SendAsync(AuthApiHost.Anonymous(HttpMethod.Post, Path, body), Cancellation);
}
