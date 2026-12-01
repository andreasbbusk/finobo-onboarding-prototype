using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Modules.Household;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Household;

/// <summary>Send, revoke and the public landing lookup, with a scripted mailer.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class HouseholdInviteWiringTests
{
    private const string InvitedEmail = "partner@finobo.dk";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sending_an_invite_shows_up_as_the_live_invite_on_get()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var sent = await SendInviteAsync(host);
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        using var response = await host.Client.SendAsync(HouseholdApiHost.Authenticated(), Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        using var payload = JsonDocument.Parse(body);
        var invite = payload.RootElement.GetProperty("invite");

        Assert.Equal(InvitedEmail, invite.GetProperty("email").GetString());
        Assert.False(string.IsNullOrEmpty(invite.GetProperty("expires_at").GetString()));
        Assert.False(string.IsNullOrEmpty(invite.GetProperty("created_at").GetString()));
    }

    [Fact]
    public async Task Sending_an_invite_mails_the_landing_link_and_never_puts_the_token_on_the_wire()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var sent = await SendInviteAsync(host);
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        var mailed = Assert.Single(host.Email.Sent);
        Assert.Equal(InvitedEmail, mailed.To);
        Assert.Equal(
            $"https://app.finobo.test/household/invite?token={ScriptedHouseholdRepository.RawInviteToken}",
            LinkIn(mailed.Html));

        var body = await sent.Content.ReadAsStringAsync(Cancellation);
        Assert.DoesNotContain(ScriptedHouseholdRepository.RawInviteToken, body, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Accepted), MemberType = typeof(PlusAddressCases))]
    public async Task Sending_an_invite_to_an_address_the_policy_accepts_stores_and_mails_it(
        string environment,
        string address)
    {
        await using var host = await HouseholdApiHost.StartAsync(environment);

        using var sent = await SendInviteAsync(host, address);

        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);
        Assert.Equal(address, host.Repository.Household?.Invite?.Email);
        Assert.Equal(address, Assert.Single(host.Email.Sent).To);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Refused), MemberType = typeof(PlusAddressCases))]
    public async Task Sending_an_invite_refuses_a_plus_address_before_the_row_or_the_mail(
        string environment,
        string address)
    {
        await using var host = await HouseholdApiHost.StartAsync(environment);

        using var sent = await SendInviteAsync(host, address);

        await PlusAddressCases.AssertRefusedAsync(sent, environment);
        Assert.Null(host.Repository.Household?.Invite);
        Assert.Empty(host.Email.Sent);
    }

    [Fact]
    public async Task Sending_an_invite_is_500_when_the_mailer_does_not_deliver()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var first = await SendInviteAsync(host);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        var liveInvite = host.Repository.Household?.Invite;

        host.Email.Delivery = EmailDelivery.Failed(EmailFailureReasons.HttpError);

        using var sent = await SendInviteAsync(host, "other@finobo.dk");

        Assert.Equal(HttpStatusCode.InternalServerError, sent.StatusCode);
        Assert.Equal(liveInvite, host.Repository.Household?.Invite);
        Assert.Empty(host.Repository.UnmailedInvites);
    }

    /// <summary>Pulls the <c>href</c> out of the mail's one link, so the assertion above states the URL, not the markup.</summary>
    private static string LinkIn(string html)
    {
        const string marker = "href=\"";
        var start = html.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = html.IndexOf('"', start);

        return html[start..end];
    }

    [Fact]
    public async Task Revoking_the_invite_clears_it_from_get()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var sent = await SendInviteAsync(host);
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        using var revoked = await host.Client.SendAsync(
            HouseholdApiHost.Authenticated(HttpMethod.Delete, "/household/invite"),
            Cancellation);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);

        using var response = await host.Client.SendAsync(HouseholdApiHost.Authenticated(), Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        using var payload = JsonDocument.Parse(body);
        Assert.Equal(JsonValueKind.Null, payload.RootElement.GetProperty("invite").ValueKind);
    }

    [Fact]
    public async Task Accepting_an_invite_calls_the_injected_port_and_answers_204()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var sent = await SendInviteAsync(host);
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        using var accepted = await AcceptInviteAsync(host, ScriptedHouseholdRepository.RawInviteToken);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);

        using var response = await host.Client.SendAsync(HouseholdApiHost.Authenticated(), Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        using var payload = JsonDocument.Parse(body);
        Assert.Equal(JsonValueKind.Null, payload.RootElement.GetProperty("invite").ValueKind);
    }

    [Fact]
    public async Task Accepting_an_unknown_token_is_a_bad_request()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var accepted = await AcceptInviteAsync(host, "not-the-scripted-token");
        var envelope = await ErrorEnvelopeView.ReadAsync(accepted);

        Assert.Equal(HttpStatusCode.BadRequest, accepted.StatusCode);
        Assert.Equal(HouseholdMessages.InviteTokenInvalid, envelope.Message);
    }

    private static Task<HttpResponseMessage> AcceptInviteAsync(HouseholdApiHost host, string token)
    {
        var request = HouseholdApiHost.Authenticated(HttpMethod.Post, "/household/invite/accept");
        request.Content = new StringContent($$"""{"token":"{{token}}"}""", Encoding.UTF8, "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }

    [Fact]
    public async Task Resolving_a_live_invite_without_a_session_is_unguarded_and_never_echoes_the_token()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await host.Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/household/invite?token={ScriptedHouseholdRepository.RawInviteToken}"),
            Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = JsonDocument.Parse(body);
        Assert.True(payload.RootElement.TryGetProperty("has_login", out _));
        Assert.False(payload.RootElement.TryGetProperty("email", out _));
        Assert.DoesNotContain(ScriptedHouseholdRepository.RawInviteToken, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resolving_an_unknown_token_is_404()
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await host.Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "/household/invite?token=not-the-scripted-token"),
            Cancellation);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", envelope.Code);
        Assert.Equal(HouseholdMessages.InviteNotFound, envelope.Message);
    }

    [Theory]
    [InlineData("/household/invite")]
    [InlineData("/household/invite?token=")]
    [InlineData("/household/invite?token=%20%20")]
    public async Task Resolving_without_a_usable_token_is_a_bad_request(string path)
    {
        await using var host = await HouseholdApiHost.StartAsync();

        using var response = await host.Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, path), Cancellation);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", envelope.Code);
    }

    private static Task<HttpResponseMessage> SendInviteAsync(HouseholdApiHost host, string email = InvitedEmail)
    {
        var request = HouseholdApiHost.Authenticated(HttpMethod.Post, "/household/invite");
        request.Content = new StringContent(
            $$"""{"email":"{{email}}","first_name":"Ane"}""",
            Encoding.UTF8,
            "application/json");

        return host.Client.SendAsync(request, Cancellation);
    }
}
