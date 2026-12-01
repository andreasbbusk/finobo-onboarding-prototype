using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Modules.Auth;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Auth;

/// <summary>The password reset at the wire; the provider is scripted at the socket so the real client runs.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthPasswordResetTests
{
    private const string Known = """{"email":"kunde@finobo.dk"}""";

    private const string Unknown = """{"email":"ingen@finobo.dk"}""";

    private const string Code = "12345678";

    private const string Replacement = "Nyt-Kodeord-1";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // The id is asserted as a real uuid because a shape comparison passes `Guid.Empty`.
    [Fact]
    public async Task Forgot_password_answers_a_known_and_an_unknown_address_identically()
    {
        await using var host = await AuthApiHost.StartAsync();

        var (knownStatus, knownBody) = await AnsweredAsync(host, Known);
        host.People.Accounts.Registered = null;
        var (unknownStatus, unknownBody) = await AnsweredAsync(host, Unknown);

        Assert.Equal(HttpStatusCode.Accepted, knownStatus);
        Assert.Equal(knownStatus, unknownStatus);
        Assert.Equal(Shape(knownBody), Shape(unknownBody));
        Assert.NotEqual(Guid.Empty, FlowIdOf(unknownBody));
    }

    // A constant decoy would identify "no account" as plainly as a different status.
    [Fact]
    public async Task Forgot_password_answers_a_different_id_to_every_address_with_no_account()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.People.Accounts.Registered = null;

        var (_, first) = await AnsweredAsync(host, Unknown);
        var (_, second) = await AnsweredAsync(host, """{"email":"ingen-anden@finobo.dk"}""");

        Assert.NotEqual(FlowIdOf(first), FlowIdOf(second));
    }

    [Fact]
    public async Task Forgot_password_answers_202_with_the_flow_id_and_nothing_else()
    {
        await using var host = await AuthApiHost.StartAsync();

        var body = await PostAsync(host, "/auth/forgot-password", Known, HttpStatusCode.Accepted);

        Assert.Equal(["flowId"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(host.Emails.Resets.Flow?.Id, body.GetProperty("flowId").GetGuid());
    }

    [Fact]
    public async Task Forgot_password_asks_the_provider_to_open_a_reset_and_mail_its_code()
    {
        await using var host = await AuthApiHost.StartAsync();

        await PostAsync(host, "/auth/forgot-password", Known, HttpStatusCode.Accepted);

        Assert.Equal(
            [ScriptedNativeAuthentication.ResetStartStep, "reset-challenge"],
            host.Identity.Steps);
    }

    [Fact]
    public async Task Forgot_password_reaches_no_provider_for_an_address_with_no_account()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.People.Accounts.Registered = null;

        await PostAsync(host, "/auth/forgot-password", Unknown, HttpStatusCode.Accepted);

        Assert.Empty(host.Identity.Steps);
        Assert.Null(host.Emails.Resets.Flow);
    }

    [Fact]
    public async Task Forgot_password_answers_202_for_an_address_the_provider_refuses()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Identity.FailsAt = ScriptedNativeAuthentication.ResetStartStep;
        host.Identity.FailureCode = "user_not_found";

        await PostAsync(host, "/auth/forgot-password", Known, HttpStatusCode.Accepted);

        Assert.Null(host.Emails.Resets.Flow);
    }

    [Fact]
    public async Task Forgot_password_escalates_a_provider_outage_ahead_of_its_own_answer()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Identity.FailsAt = ScriptedNativeAuthentication.ResetStartStep;
        host.Identity.FailureStatus = HttpStatusCode.InternalServerError;

        using var response = await SendAsync(host, "/auth/forgot-password", Known);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Theory]
    [InlineData("no email at all", "{}")]
    [InlineData("an address the pattern refuses", """{"email":"ikke-en-adresse"}""")]
    [InlineData("a redirect the contract no longer carries", """{"redirectTo":"https://x.test"}""")]
    public async Task Forgot_password_refuses_a_body_the_contract_refuses(string _, string body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await SendAsync(host, "/auth/forgot-password", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Identity.Steps);
    }

    [Fact]
    public async Task Confirm_answers_200_with_the_account_and_a_fresh_session()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;

        var body = await PostAsync(host, "/auth/forgot-password/confirm", Confirming(flowId), HttpStatusCode.OK);

        Assert.Equal(["user", "session"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(AuthApiHost.CallerId.ToString(), body.GetProperty("user").GetProperty("id").GetString());
        Assert.Equal(
            host.Identity.IssuedAccessToken,
            body.GetProperty("session").GetProperty("accessToken").GetString());
    }

    // The revoke is a Graph call, so only the two lists together pin the order.
    [Fact]
    public async Task Confirm_redeems_the_code_before_it_revokes_and_writes_the_password_after()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;

        await PostAsync(host, "/auth/forgot-password/confirm", Confirming(flowId), HttpStatusCode.OK);

        Assert.Equal(
            [
                ScriptedNativeAuthentication.ResetStartStep,
                "reset-challenge",
                ScriptedNativeAuthentication.ResetContinueStep,
                ScriptedNativeAuthentication.ResetSubmitStep,
                ScriptedNativeAuthentication.ResetPollStep,
                "initiate",
                "challenge",
                "token",
            ],
            host.Identity.Steps);
        Assert.Equal([AuthApiHost.CallerId], host.Accounts.Revoked);
        Assert.Contains($"oob={Code}", host.Identity.Bodies[2], StringComparison.Ordinal);
        Assert.Contains("new_password=", host.Identity.Bodies[3], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Confirm_raises_the_floor_and_spends_the_flow()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;

        await PostAsync(host, "/auth/forgot-password/confirm", Confirming(flowId), HttpStatusCode.OK);

        Assert.NotNull(host.People.Floor.Floor);
        Assert.Null(host.Emails.Resets.Flow);
    }

    [Fact]
    public async Task Confirm_answers_one_refusal_for_a_wrong_code_and_for_a_flow_that_is_not_there()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;
        host.Identity.FailsAt = ScriptedNativeAuthentication.ResetContinueStep;

        using var wrongCode = await SendAsync(host, "/auth/forgot-password/confirm", Confirming(flowId));
        using var unknownFlow = await SendAsync(
            host, "/auth/forgot-password/confirm", Confirming(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, wrongCode.StatusCode);
        Assert.Equal(
            ("bad_request", AuthModuleMessages.InvalidPasswordResetCode),
            await ErrorAsync(wrongCode));
        Assert.Equal(await ErrorAsync(wrongCode), await ErrorAsync(unknownFlow));
    }

    [Fact]
    public async Task Confirm_charges_the_attempt_a_wrong_code_costs_and_revokes_nothing()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;
        host.Identity.FailsAt = ScriptedNativeAuthentication.ResetContinueStep;

        await SendAsync(host, "/auth/forgot-password/confirm", Confirming(flowId));

        Assert.Equal(1, host.Emails.Resets.Flow?.Attempts);
        Assert.Empty(host.Accounts.Revoked);
    }

    [Fact]
    public async Task Confirm_stops_accepting_a_flow_once_its_attempts_are_spent()
    {
        await using var host = await OpenedAsync();
        var flow = host.Emails.Resets.Flow!;
        host.Emails.Resets.Flow = flow with { Attempts = PasswordResetPolicy.MaxAttempts };

        using var response = await SendAsync(host, "/auth/forgot-password/confirm", Confirming(flow.Id));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(2, host.Identity.Steps.Count);
    }

    [Fact]
    public async Task Confirm_refuses_a_flow_whose_address_now_names_another_person()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;
        host.People.Accounts.Registered = new RegisteredPerson(Guid.NewGuid(), Guid.NewGuid());

        using var response = await SendAsync(host, "/auth/forgot-password/confirm", Confirming(flowId));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Accounts.Revoked);
    }

    // The provider's banned-password list is not published, so our contract cannot catch this.
    [Fact]
    public async Task A_password_the_provider_refuses_answers_401_saying_it_did_not_change()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;
        host.Identity.FailsAt = ScriptedNativeAuthentication.ResetSubmitStep;

        using var response = await SendAsync(host, "/auth/forgot-password/confirm", Confirming(flowId));
        var details = await DetailsAsync(response);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(details.GetProperty("passwordChanged").GetBoolean());
        Assert.NotEmpty(host.Accounts.Revoked);
    }

    [Fact]
    public async Task A_completion_the_provider_reports_as_failed_answers_the_same_401()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;
        host.Identity.PollStatus = "failed";

        using var response = await SendAsync(host, "/auth/forgot-password/confirm", Confirming(flowId));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False((await DetailsAsync(response)).GetProperty("passwordChanged").GetBoolean());
    }

    // Mirrored in the contract so the common refusal is a 400 before any revoke (D155).
    [Theory]
    [InlineData("two character classes", "sommerfu")]
    [InlineData("shorter than the floor", "Somm1x")]
    [InlineData("a character outside the allowed set", "Sommer1æ")]
    public async Task Confirm_refuses_a_password_the_provider_would_refuse_before_it_reaches_it(
        string _,
        string password)
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;

        using var response = await SendAsync(
            host,
            "/auth/forgot-password/confirm",
            $$"""{"flowId":"{{flowId}}","code":"{{Code}}","password":"{{password}}","confirm":"{{password}}"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(2, host.Identity.Steps.Count);
        Assert.Empty(host.Accounts.Revoked);
    }

    // The same key the session-scoped change reports, so `apps/web` reads one value for both.
    [Fact]
    public async Task Confirm_reports_a_policy_refusal_under_the_key_the_client_reads()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;

        using var response = await SendAsync(
            host,
            "/auth/forgot-password/confirm",
            $$"""{"flowId":"{{flowId}}","code":"{{Code}}","password":"sommerfugl","confirm":"sommerfugl"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(AuthFieldRules.PasswordPolicyMessage, await BodyTextAsync(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Confirm_refuses_a_password_that_does_not_match_its_confirmation()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;

        using var response = await SendAsync(
            host,
            "/auth/forgot-password/confirm",
            $$"""{"flowId":"{{flowId}}","code":"{{Code}}","password":"{{Replacement}}","confirm":"Andet-Kodeord-1"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("passwords_do_not_match", await BodyTextAsync(response), StringComparison.Ordinal);
        Assert.Empty(host.Accounts.Revoked);
    }

    [Theory]
    [InlineData("a code of the wrong length", "1234")]
    [InlineData("no code at all", null)]
    public async Task Confirm_refuses_a_code_the_contract_refuses(string _, string? code)
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Resets.Flow!.Id;
        var typed = code is null ? "" : $$""""code":"{{code}}","""";

        using var response = await SendAsync(
            host,
            "/auth/forgot-password/confirm",
            $$"""{"flowId":"{{flowId}}",{{typed}}"password":"{{Replacement}}","confirm":"{{Replacement}}"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(2, host.Identity.Steps.Count);
    }

    [Theory]
    [InlineData("/auth/forgot-password", Known)]
    [InlineData("/auth/forgot-password/confirm", null)]
    public async Task Neither_reset_endpoint_sets_a_cookie(string path, string? body)
    {
        await using var host = await OpenedAsync();
        var typed = body ?? Confirming(host.Emails.Resets.Flow!.Id);

        using var response = await SendAsync(host, path, typed);

        Assert.DoesNotContain(
            "Set-Cookie",
            response.Headers.Select(header => header.Key),
            StringComparer.OrdinalIgnoreCase);
    }

    private static string Confirming(Guid flowId) =>
        $$"""{"flowId":"{{flowId}}","code":"{{Code}}","password":"{{Replacement}}","confirm":"{{Replacement}}"}""";

    /// <summary>A host with a reset already open.</summary>
    private static async Task<AuthApiHost> OpenedAsync()
    {
        var host = await AuthApiHost.StartAsync();

        using var response = await host.Client.SendAsync(
            AuthApiHost.Anonymous(HttpMethod.Post, "/auth/forgot-password", Known), Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        return host;
    }

    /// <summary>The property names the body carries.</summary>
    private static string Shape(string body)
    {
        using var payload = JsonDocument.Parse(body);

        return string.Join(
            ',',
            payload.RootElement.EnumerateObject().Select(property => $"{property.Name}:{property.Value.ValueKind}"));
    }

    /// <summary>The flow id one answer carried.</summary>
    private static Guid FlowIdOf(string body)
    {
        using var payload = JsonDocument.Parse(body);

        return payload.RootElement.GetProperty("flowId").GetGuid();
    }

    private static async Task<(HttpStatusCode Status, string Body)> AnsweredAsync(AuthApiHost host, string body)
    {
        using var response = await SendAsync(host, "/auth/forgot-password", body);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(Cancellation));
    }

    private static async Task<HttpResponseMessage> SendAsync(AuthApiHost host, string path, string? body) =>
        await host.Client.SendAsync(AuthApiHost.Anonymous(HttpMethod.Post, path, body), Cancellation);

    private static async Task<JsonElement> PostAsync(
        AuthApiHost host,
        string path,
        string body,
        HttpStatusCode expected)
    {
        using var response = await SendAsync(host, path, body);

        Assert.Equal(expected, response.StatusCode);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.Clone();
    }

    private static async Task<string> BodyTextAsync(HttpResponseMessage response) =>
        await response.Content.ReadAsStringAsync(Cancellation);

    private static async Task<JsonElement> DetailsAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.GetProperty("error").GetProperty("details").Clone();
    }

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        return (error.GetProperty("code").GetString()!, error.GetProperty("message").GetString()!);
    }
}
