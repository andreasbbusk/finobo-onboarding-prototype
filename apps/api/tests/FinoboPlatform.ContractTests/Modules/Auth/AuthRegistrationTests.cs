using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Telemetry;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Auth;

/// <summary>The registration endpoints at the wire; the tenant is scripted at the socket so the real client runs.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthRegistrationTests
{
    private const string SignUpBody =
        """{"email":"kunde@finobo.dk","first_name":" Test ","last_name":"Bruger"}""";

    private const string Code = "12345678";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Signup_answers_202_with_the_flow_id_and_nothing_else()
    {
        await using var host = await AuthApiHost.StartAsync();

        var body = await PostAsync(host, "/auth/signup", SignUpBody, HttpStatusCode.Accepted);

        Assert.Equal(["flowId"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(host.Emails.Registrations.Flow?.Id, body.GetProperty("flowId").GetGuid());
    }

    [Fact]
    public async Task Signup_publishes_no_location_header()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup", SignUpBody);

        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Signup_creates_the_person_row_with_no_login_and_the_trimmed_names()
    {
        await using var host = await AuthApiHost.StartAsync();

        await PostAsync(host, "/auth/signup", SignUpBody, HttpStatusCode.Accepted);

        var created = Assert.Single(host.People.Provisioner.Created);
        Assert.Equal("kunde@finobo.dk", created.Contact.Email);
        Assert.Equal("Test", created.FirstName);
        Assert.Equal("Bruger", created.LastName);
        Assert.Empty(host.People.Provisioner.Provisioned);
        Assert.Empty(host.People.Provisioner.Linked);
    }

    [Fact]
    public async Task Signup_asks_the_tenant_to_open_a_registration_and_mail_its_code()
    {
        await using var host = await AuthApiHost.StartAsync();

        await PostAsync(host, "/auth/signup", SignUpBody, HttpStatusCode.Accepted);

        Assert.Equal(
            [ScriptedNativeAuthentication.SignUpStartStep, "signup-challenge"],
            host.Identity.Steps);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Accepted), MemberType = typeof(PlusAddressCases))]
    public async Task Signup_opens_a_registration_for_an_address_the_policy_accepts(string environment, string address)
    {
        await using var host = await AuthApiHost.StartAsync(environment);

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup", SignUp(address));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(address, Assert.Single(host.People.Provisioner.Created).Contact.Email);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Refused), MemberType = typeof(PlusAddressCases))]
    public async Task Signup_refuses_a_plus_address_before_the_person_row_or_the_tenant(
        string environment,
        string address)
    {
        await using var host = await AuthApiHost.StartAsync(environment);

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup", SignUp(address));

        await PlusAddressCases.AssertRefusedAsync(response, environment);
        Assert.Empty(host.People.Provisioner.Created);
        Assert.Null(host.Emails.Registrations.Flow);
        Assert.Empty(host.Identity.Steps);
    }

    [Fact]
    public async Task Signup_answers_409_for_an_address_the_tenant_already_holds()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Identity.FailsAt = ScriptedNativeAuthentication.SignUpStartStep;
        host.Identity.FailureCode = IdentityErrorCodes.UserAlreadyExists;

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup", SignUpBody);

        // Sign-up discloses existence by design.
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            ("conflict", AuthModuleMessages.AccountAlreadyExists),
            await ErrorAsync(response));
    }

    [Fact]
    public async Task Signup_escalates_a_tenant_outage_ahead_of_its_own_refusal()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Identity.FailsAt = ScriptedNativeAuthentication.SignUpStartStep;
        host.Identity.FailureStatus = HttpStatusCode.InternalServerError;

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup", SignUpBody);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Theory]
    [InlineData("no names at all", """{"email":"kunde@finobo.dk"}""")]
    [InlineData(
        "whitespace-only names",
        """{"email":"kunde@finobo.dk","first_name":"   ","last_name":"Bruger"}""")]
    [InlineData(
        "an address the pattern refuses",
        """{"email":"ikke-en-adresse","first_name":"Test","last_name":"Bruger"}""")]
    public async Task Signup_refuses_a_body_the_contract_refuses(string _, string body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Identity.Steps);
    }

    // The customer types no password at sign-up; it is drawn server-side (D145).
    [Fact]
    public async Task Signup_publishes_no_password_field_at_all()
    {
        await using var host = await AuthApiHost.StartAsync();

        await PostAsync(
            host,
            "/auth/signup",
            """{"email":"kunde@finobo.dk","first_name":"Test","last_name":"Bruger","password":"tastet"}""",
            HttpStatusCode.Accepted);

        Assert.Equal(2, host.Identity.Steps.Count);
    }

    [Fact]
    public async Task Confirm_answers_201_with_the_account_and_its_session()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;

        var body = await PostAsync(host, "/auth/signup/confirm", Confirming(flowId), HttpStatusCode.Created);

        Assert.Equal(AuthApiHost.CallerId.ToString(), body.GetProperty("user").GetProperty("id").GetString());
        Assert.Equal(
            host.Identity.IssuedAccessToken,
            body.GetProperty("session").GetProperty("accessToken").GetString());
    }

    [Fact]
    public async Task Confirm_presents_the_code_and_finishes_at_the_token_grant()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;

        await PostAsync(host, "/auth/signup/confirm", Confirming(flowId), HttpStatusCode.Created);

        Assert.Equal(
            [
                ScriptedNativeAuthentication.SignUpStartStep,
                "signup-challenge",
                ScriptedNativeAuthentication.SignUpContinueStep,
                "token",
            ],
            host.Identity.Steps);
        Assert.Contains($"oob={Code}", host.Identity.Bodies[2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Confirm_supplies_a_password_the_tenants_rule_accepts_when_it_is_asked_for()
    {
        await using var host = await OpenedAsync(demandsACredential: true);
        var flowId = host.Emails.Registrations.Flow!.Id;

        await PostAsync(host, "/auth/signup/confirm", Confirming(flowId), HttpStatusCode.Created);

        var supplied = Uri.UnescapeDataString(
            host.Identity.Bodies[3]
                .Split('&')
                .First(field => field.StartsWith("password=", StringComparison.Ordinal))["password=".Length..]
                .Replace('+', ' '));

        Assert.True(AuthFieldRules.MeetsPasswordPolicy(supplied));
    }

    [Fact]
    public async Task Confirm_links_the_new_account_to_the_person_the_flow_names()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;

        await PostAsync(host, "/auth/signup/confirm", Confirming(flowId), HttpStatusCode.Created);

        Assert.Equal(
            [(AuthApiHost.PersonId, AuthApiHost.CallerId)],
            host.People.Provisioner.Linked);
    }

    [Fact]
    public async Task Confirm_captures_the_funnel_event_against_the_new_account()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;

        await PostAsync(host, "/auth/signup/confirm", Confirming(flowId), HttpStatusCode.Created);

        var captured = Assert.Single(host.Analytics.Captured);
        Assert.Equal(AnalyticsEvent.AuthSignedUp, captured.Name);
        Assert.Equal(AuthApiHost.CallerId.ToString(), captured.DistinctId);
    }

    [Fact]
    public async Task Confirm_spends_the_flow()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;

        await PostAsync(host, "/auth/signup/confirm", Confirming(flowId), HttpStatusCode.Created);

        Assert.Null(host.Emails.Registrations.Flow);
    }

    [Fact]
    public async Task Confirm_answers_one_refusal_for_a_wrong_code_and_for_a_flow_that_is_not_there()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;
        host.Identity.FailsAt = ScriptedNativeAuthentication.SignUpContinueStep;

        using var wrongCode = await SendAsync(host, HttpMethod.Post, "/auth/signup/confirm", Confirming(flowId));
        using var unknownFlow = await SendAsync(
            host, HttpMethod.Post, "/auth/signup/confirm", Confirming(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, wrongCode.StatusCode);
        Assert.Equal(await ErrorAsync(wrongCode), await ErrorAsync(unknownFlow));
    }

    // Only the funnel's confirm stamps completion, so finishing its flow here is unrepairable.
    [Fact]
    public async Task Confirm_refuses_the_funnels_flow_the_way_it_refuses_an_unknown_one()
    {
        await using var host = await OpenedAsync();
        var flow = host.Emails.Registrations.Flow!;
        host.Emails.Registrations.Flow = flow with { Kind = SignUpFlowKind.OnboardingSignUp };

        using var funnelFlow = await SendAsync(
            host, HttpMethod.Post, "/auth/signup/confirm", Confirming(flow.Id));
        using var unknownFlow = await SendAsync(
            host, HttpMethod.Post, "/auth/signup/confirm", Confirming(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, funnelFlow.StatusCode);
        Assert.Equal(await ErrorAsync(unknownFlow), await ErrorAsync(funnelFlow));
        Assert.NotNull(host.Emails.Registrations.Flow);
    }

    [Fact]
    public async Task Verify_email_resends_for_the_funnels_flow_too()
    {
        await using var host = await OpenedAsync();
        var flow = host.Emails.Registrations.Flow!;
        host.Emails.Registrations.Flow = flow with { Kind = SignUpFlowKind.OnboardingSignUp };

        using var response = await SendAsync(
            host, HttpMethod.Post, "/auth/verify-email", $$"""{"flowId":"{{flow.Id}}"}""");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    // Only the grant names the account, so a failure there leaves one with no id at the tenant.
    [Theory]
    [InlineData("a client-side refusal", HttpStatusCode.BadRequest, HttpStatusCode.BadRequest)]
    [InlineData("an outage", HttpStatusCode.ServiceUnavailable, HttpStatusCode.BadGateway)]
    public async Task A_grant_that_fails_spends_the_flow_and_deletes_the_account_by_address(
        string _,
        HttpStatusCode refusal,
        HttpStatusCode expected)
    {
        await using var host = await OpenedAsync(demandsACredential: true);
        var flowId = host.Emails.Registrations.Flow!.Id;
        host.Accounts.FoundAccount = Guid.NewGuid();
        host.Identity.FailsAt = "token";
        host.Identity.FailureStatus = refusal;

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup/confirm", Confirming(flowId));

        Assert.Equal(expected, response.StatusCode);
        Assert.Null(host.Emails.Registrations.Flow);
        Assert.Equal(["kunde@finobo.dk"], host.Accounts.Lookups);
        Assert.Contains("DeleteAccountAsync", host.Accounts.Calls);
    }

    // Proves the compensation above is tied to the grant, not to any refusal.
    [Fact]
    public async Task A_refused_code_reaches_the_directory_not_at_all()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;
        host.Identity.FailsAt = ScriptedNativeAuthentication.SignUpContinueStep;

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup/confirm", Confirming(flowId));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Accounts.Calls);
        Assert.NotNull(host.Emails.Registrations.Flow);
    }

    [Fact]
    public async Task Confirm_charges_the_attempt_a_wrong_code_costs()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;
        host.Identity.FailsAt = ScriptedNativeAuthentication.SignUpContinueStep;

        await SendAsync(host, HttpMethod.Post, "/auth/signup/confirm", Confirming(flowId));

        Assert.Equal(1, host.Emails.Registrations.Flow?.Attempts);
    }

    [Fact]
    public async Task Confirm_stops_accepting_a_flow_once_its_attempts_are_spent()
    {
        await using var host = await OpenedAsync();
        var flow = host.Emails.Registrations.Flow!;
        host.Emails.Registrations.Flow = flow with { Attempts = SignUpPolicy.MaxAttempts };

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup/confirm", Confirming(flow.Id));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(2, host.Identity.Steps.Count);
    }

    [Theory]
    [InlineData("a code of the wrong length", """{"flowId":"11111111-1111-4111-8111-111111111111","code":"1234"}""")]
    [InlineData("no flow id", """{"code":"12345678"}""")]
    [InlineData("a flow id that is not a uuid", """{"flowId":"not-a-uuid","code":"12345678"}""")]
    public async Task Confirm_refuses_a_body_the_contract_refuses(string _, string body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await SendAsync(host, HttpMethod.Post, "/auth/signup/confirm", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Identity.Steps);
    }

    [Fact]
    public async Task Verify_email_resends_the_pending_code_and_answers_204()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;

        using var response = await SendAsync(
            host, HttpMethod.Post, "/auth/verify-email", $$"""{"flowId":"{{flowId}}"}""");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(3, host.Identity.Steps.Count);
        Assert.Equal("signup-challenge", host.Identity.Steps[^1]);
    }

    // No session exists before the code comes back; the flow id is the credential.
    [Fact]
    public async Task Verify_email_needs_no_session_at_all()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;

        using var response = await host.Client.SendAsync(
            AuthApiHost.Anonymous(HttpMethod.Post, "/auth/verify-email", $$"""{"flowId":"{{flowId}}"}"""),
            Cancellation);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Verify_email_refuses_a_flow_id_that_names_nothing()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await SendAsync(
            host, HttpMethod.Post, "/auth/verify-email", $$"""{"flowId":"{{Guid.NewGuid()}}"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            ("bad_request", AuthModuleMessages.InvalidSignUpCode),
            await ErrorAsync(response));
    }

    [Fact]
    public async Task Verify_email_charges_no_attempt()
    {
        await using var host = await OpenedAsync();
        var flowId = host.Emails.Registrations.Flow!.Id;

        await SendAsync(host, HttpMethod.Post, "/auth/verify-email", $$"""{"flowId":"{{flowId}}"}""");

        Assert.Equal(0, host.Emails.Registrations.Flow?.Attempts);
    }

    [Theory]
    [InlineData("/auth/signup", SignUpBody)]
    [InlineData("/auth/signup/invite", $$"""{"inviteToken":"{{AuthApiHost.LiveInviteToken}}"}""")]
    [InlineData("/auth/signup/confirm", """{"flowId":"11111111-1111-4111-8111-111111111111","code":"12345678"}""")]
    [InlineData("/auth/verify-email", """{"flowId":"11111111-1111-4111-8111-111111111111"}""")]
    public async Task No_registration_endpoint_sets_a_cookie(string path, string body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await SendAsync(host, HttpMethod.Post, path, body);

        Assert.DoesNotContain(
            "Set-Cookie",
            response.Headers.Select(header => header.Key),
            StringComparer.OrdinalIgnoreCase);
    }

    private static string SignUp(string email) =>
        JsonSerializer.Serialize(new { email, first_name = "Test", last_name = "Bruger" });

    private static string Confirming(Guid flowId) => $$"""{"flowId":"{{flowId}}","code":"{{Code}}"}""";

    /// <summary>A host with a registration already open.</summary>
    private static async Task<AuthApiHost> OpenedAsync(bool demandsACredential = false)
    {
        var host = await AuthApiHost.StartAsync();

        using var response = await host.Client.SendAsync(
            AuthApiHost.Anonymous(HttpMethod.Post, "/auth/signup", SignUpBody), Cancellation);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        host.Identity.DemandsACredential = demandsACredential;

        return host;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        AuthApiHost host,
        HttpMethod method,
        string path,
        string? body) =>
        await host.Client.SendAsync(AuthApiHost.Anonymous(method, path, body), Cancellation);

    private static async Task<JsonElement> PostAsync(
        AuthApiHost host,
        string path,
        string body,
        HttpStatusCode expected)
    {
        using var response = await SendAsync(host, HttpMethod.Post, path, body);

        Assert.Equal(expected, response.StatusCode);

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.Clone();
    }

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        return (error.GetProperty("code").GetString()!, error.GetProperty("message").GetString()!);
    }
}
