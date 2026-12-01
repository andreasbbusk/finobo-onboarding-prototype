using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Modules.Auth;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Auth;

/// <summary><c>PATCH /auth/email</c> and its two confirm steps over the wire.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed partial class AuthEmailChangeTests
{
    private const string NewEmail = "ny-adresse@finobo.dk";

    private const string EmailBody = $$"""{"email":"{{NewEmail}}"}""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Update_email_answers_202_with_the_flow_id_and_nothing_else()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await StartAsync(host, EmailBody);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(["flowId"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(host.Emails.Flows.PendingChange!.Id, body.GetProperty("flowId").GetGuid());
    }

    [Fact]
    public async Task Update_email_mails_the_code_to_the_current_address_and_changes_nothing_yet()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await StartAsync(host, EmailBody);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        Assert.Equal(AuthApiHost.PersonRowEmail, Assert.Single(host.Emails.Mail.Sent).To);
        Assert.Empty(host.Accounts.Addresses);
        Assert.Empty(host.People.Mirror.MirroredEmails);
    }

    // Otherwise the endpoint is an enumeration oracle.
    [Fact]
    public async Task Update_email_answers_the_same_202_for_an_address_the_directory_already_has()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Accounts.Failure = new IdentityFailure(400, "Request_BadRequest");

        using var response = await StartAsync(host, EmailBody);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(host.Accounts.Calls);
    }

    [Fact]
    public async Task Update_email_refuses_the_address_the_account_already_holds()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await StartAsync(host, $$"""{"email":"{{AuthApiHost.PersonRowEmail}}"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            ("bad_request", AuthModuleMessages.EmailUnchanged),
            await ErrorAsync(response));
        Assert.Empty(host.Emails.Mail.Sent);
    }

    [Fact]
    public async Task Update_email_answers_502_when_the_provider_would_not_take_the_message()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Emails.Mail.Delivery = EmailDelivery.Failed(EmailFailureReasons.HttpError, 422);

        using var response = await StartAsync(host, EmailBody);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("bad_gateway", (await ErrorAsync(response)).Code);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Accepted), MemberType = typeof(PlusAddressCases))]
    public async Task Update_email_opens_a_change_to_an_address_the_policy_accepts(string environment, string address)
    {
        await using var host = await AuthApiHost.StartAsync(environment);

        using var response = await StartAsync(host, Moving(address));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(address, host.Emails.Flows.PendingChange!.NewValue);
    }

    [Theory]
    [MemberData(nameof(PlusAddressCases.Refused), MemberType = typeof(PlusAddressCases))]
    public async Task Update_email_refuses_a_plus_address_before_a_flow_or_a_mail(string environment, string address)
    {
        await using var host = await AuthApiHost.StartAsync(environment);

        using var response = await StartAsync(host, Moving(address));

        await PlusAddressCases.AssertRefusedAsync(response, environment);
        Assert.Null(host.Emails.Flows.PendingChange);
        Assert.Empty(host.Emails.Mail.Sent);
    }

    [Theory]
    [InlineData("an address that is not one", """{"email":"ikke-en-adresse"}""")]
    [InlineData("an address with no TLD", """{"email":"kunde@finobo"}""")]
    public async Task Update_email_refuses_a_body_the_contract_refuses(string _, string body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await StartAsync(host, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Emails.Mail.Sent);
    }

    [Fact]
    public async Task Confirm_writes_the_new_address_to_the_directory_and_the_person_row()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await AdvancedAsync(host);

        using var response = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal((AuthApiHost.CallerId, NewEmail), Assert.Single(host.Accounts.Addresses));
        Assert.Equal((AuthApiHost.CallerId, NewEmail), Assert.Single(host.People.Mirror.MirroredEmails));
    }

    [Fact]
    public async Task Confirm_spends_the_flow_so_the_same_code_cannot_be_presented_twice()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await AdvancedAsync(host);

        using var first = await ConfirmAsync(host, Confirmation(flowId, code));
        using var second = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Single(host.Accounts.Addresses);
    }

    [Fact]
    public async Task Confirm_answers_409_when_the_directory_will_not_take_the_address()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await AdvancedAsync(host);
        host.Accounts.Failure = new IdentityFailure(400, "Request_BadRequest");

        using var response = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(("conflict", AuthModuleMessages.EmailInUse), await ErrorAsync(response));
        Assert.Empty(host.People.Mirror.MirroredEmails);
    }

    [Fact]
    public async Task Confirm_escalates_a_directory_outage_rather_than_calling_it_a_taken_address()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await AdvancedAsync(host);
        host.Accounts.Failure = new IdentityFailure(503, null);

        using var response = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Fact]
    public async Task Confirm_answers_one_refusal_for_a_wrong_code_and_for_a_flow_that_is_not_there()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await AdvancedAsync(host);

        using var wrong = await ConfirmAsync(host, Confirmation(flowId, Wrong(code)));
        using var unknown = await ConfirmAsync(host, Confirmation(Guid.NewGuid(), code));

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(await ErrorAsync(wrong), await ErrorAsync(unknown));
        Assert.Equal(
            ("bad_request", AuthModuleMessages.InvalidContactChangeCode),
            await ErrorAsync(wrong));
    }

    [Fact]
    public async Task Confirm_stops_accepting_a_flow_once_its_attempts_are_spent()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await AdvancedAsync(host);

        for (var attempt = 0; attempt < ContactChangePolicy.MaxAttempts; attempt++)
        {
            using var guess = await ConfirmAsync(host, Confirmation(flowId, Wrong(code)));
            Assert.Equal(HttpStatusCode.BadRequest, guess.StatusCode);
        }

        using var correct = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.BadRequest, correct.StatusCode);
        Assert.Empty(host.Accounts.Addresses);
    }

    [Theory]
    [InlineData("no flow id", """{"code":"123456"}""")]
    [InlineData("no code", """{"flowId":"5f3b1c2e-8d4a-4f5b-9c1d-2e3f4a5b6c7d"}""")]
    [InlineData("a flow id that is not a uuid", """{"flowId":"not-a-uuid","code":"123456"}""")]
    [InlineData(
        "a code that is not six characters",
        """{"flowId":"5f3b1c2e-8d4a-4f5b-9c1d-2e3f4a5b6c7d","code":"12345"}""")]
    public async Task Confirm_refuses_a_body_the_contract_refuses(string _, string body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await ConfirmAsync(host, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Accounts.Calls);
    }

    // Same path for both, so the 401 is the guard running before binding, not an unreadable body.
    [Fact]
    public async Task Confirm_answers_401_before_it_validates_the_body()
    {
        const string Body = """{"flowId":"not-a-uuid","code":"12345"}""";
        await using var host = await AuthApiHost.StartAsync();

        using var refused = await host.Client.SendAsync(
            AuthApiHost.Anonymous(HttpMethod.Post, "/auth/email/confirm", Body), Cancellation);
        using var validated = await ConfirmAsync(host, Body);

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, validated.StatusCode);
    }

    [Fact]
    public async Task No_step_sets_a_cookie()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var started = await StartAsync(host, EmailBody);
        var flowId = (await BodyAsync(started)).GetProperty("flowId").GetGuid();
        using var advanced = await ConfirmCurrentAsync(host, Confirmation(flowId, LastCode(host)));
        using var confirmed = await ConfirmAsync(host, Confirmation(flowId, LastCode(host)));

        // A refused confirm sets no cookie either, so every step must have succeeded.
        Assert.Equal(
            (HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.NoContent),
            (started.StatusCode, advanced.StatusCode, confirmed.StatusCode));
        Assert.All(
            new[] { started, advanced, confirmed },
            response => Assert.DoesNotContain("Set-Cookie", response.Headers.Select(header => header.Key)));
    }

    [GeneratedRegex(@"\d{6}")]
    private static partial Regex SixDigits();

    private static string Moving(string email) => JsonSerializer.Serialize(new { email });

    private static string Confirmation(Guid flowId, string code) =>
        $$"""{"flowId":"{{flowId}}","code":"{{code}}"}""";

    /// <summary>A different six-digit code.</summary>
    private static string Wrong(string code) =>
        code[0] == '9' ? $"8{code[1..]}" : $"9{code[1..]}";

    private static string LastCode(AuthApiHost host) => SixDigits().Match(host.Emails.Mail.Sent[^1].Html).Value;

    /// <summary>Starts a flow and reads the current address's code from the recorded mail.</summary>
    private static async Task<(Guid FlowId, string Code)> StartedAsync(AuthApiHost host)
    {
        using var response = await StartAsync(host, EmailBody);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        return ((await BodyAsync(response)).GetProperty("flowId").GetGuid(), LastCode(host));
    }

    /// <summary>Starts a flow, proves the current address, and reads the new address's code.</summary>
    private static async Task<(Guid FlowId, string Code)> AdvancedAsync(AuthApiHost host)
    {
        var (flowId, code) = await StartedAsync(host);
        using var response = await ConfirmCurrentAsync(host, Confirmation(flowId, code));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        return (flowId, LastCode(host));
    }

    private static Task<HttpResponseMessage> StartAsync(AuthApiHost host, string body) =>
        host.Client.SendAsync(AuthApiHost.Authenticated(HttpMethod.Patch, "/auth/email", body), Cancellation);

    private static Task<HttpResponseMessage> ConfirmCurrentAsync(AuthApiHost host, string body) =>
        host.Client.SendAsync(
            AuthApiHost.Authenticated(HttpMethod.Post, "/auth/email/confirm-current", body), Cancellation);

    private static Task<HttpResponseMessage> ConfirmAsync(AuthApiHost host, string body) =>
        host.Client.SendAsync(
            AuthApiHost.Authenticated(HttpMethod.Post, "/auth/email/confirm", body), Cancellation);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return payload.RootElement.Clone();
    }

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        var error = (await BodyAsync(response)).GetProperty("error");

        return (error.GetProperty("code").GetString() ?? string.Empty,
                error.GetProperty("message").GetString() ?? string.Empty);
    }
}
