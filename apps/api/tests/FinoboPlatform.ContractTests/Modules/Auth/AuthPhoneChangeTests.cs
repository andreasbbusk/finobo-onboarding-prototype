using System.Net;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Sms;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Auth;

/// <summary><c>PATCH /auth/phone</c> and its confirm step over the wire.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AuthPhoneChangeTests
{
    private const string NewPhone = "+4522334455";

    private const string PhoneBody = $$"""{"phone":"{{NewPhone}}"}""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Update_phone_answers_202_with_the_callers_flow_and_texts_its_code_to_the_new_number()
    {
        await using var host = await AuthApiHost.StartAsync();
        var before = DateTimeOffset.UtcNow;

        using var response = await StartAsync(host, PhoneBody);
        var body = await BodyAsync(response);
        var pending = host.Phones.Flows.PendingChange!;
        var code = host.Phones.Sms.LastCode();

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(["flowId"], body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(pending.Id, body.GetProperty("flowId").GetGuid());
        Assert.Equal(
            new SmsMessage(NewPhone, $"Din Finobo kode er {code}. Den udløber om 15 minutter."),
            Assert.Single(host.Phones.Sms.Sent));
        Assert.Equal(AuthApiHost.CallerId, host.Phones.Flows.Owner);
        Assert.Equal([AuthApiHost.CallerId], host.People.Contact.Asked);
        Assert.Equal(ContactChangeCode.Hash(pending.Id, code), pending.SecretHash);
        Assert.InRange(pending.ExpiresAt, before.AddMinutes(15), DateTimeOffset.UtcNow.AddMinutes(15));
    }

    // An account from the sign-up flow has no phone yet, which is the case this route exists for.
    [Fact]
    public async Task Update_phone_adds_a_number_to_an_account_that_has_none()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.People.Contact.Contact = new PersonContact(AuthApiHost.PersonRowEmail, Phone: null);

        using var response = await StartAsync(host, PhoneBody);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(NewPhone, Assert.Single(host.Phones.Sms.Sent).To);
    }

    [Theory]
    [InlineData("a number that is not Danish", """{"phone":"+4612345678"}""")]
    [InlineData("a number with no country code", """{"phone":"22334455"}""")]
    [InlineData("a number with Arabic-Indic digits", """{"phone":"+452\u0662\u0662\u0663\u0663\u0664\u0664\u0665"}""")]
    public async Task Update_phone_refuses_a_body_the_contract_refuses(string _, string body)
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await StartAsync(host, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Phones.Sms.Sent);
    }

    [Fact]
    public async Task Update_phone_refuses_the_number_the_account_already_holds()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var response = await StartAsync(host, $$"""{"phone":"{{AuthApiHost.PersonRowPhone}}"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", AuthModuleMessages.PhoneUnchanged), await ErrorAsync(response));
        Assert.Null(host.Phones.Flows.PendingChange);
        Assert.Empty(host.Phones.Sms.Sent);
    }

    [Fact]
    public async Task Update_phone_starts_a_change_to_the_number_on_file_while_it_is_unconfirmed()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.People.Contact.Contact = new PersonContact(AuthApiHost.PersonRowEmail, AuthApiHost.PersonRowPhone);

        using var response = await StartAsync(host, $$"""{"phone":"{{AuthApiHost.PersonRowPhone}}"}""");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(AuthApiHost.PersonRowPhone, Assert.Single(host.Phones.Sms.Sent).To);
    }

    // The same body answers 202 with a session, so the 401 comes from the guard.
    [Fact]
    public async Task Update_phone_answers_401_without_a_session()
    {
        await using var host = await AuthApiHost.StartAsync();

        using var anonymousResponse = await host.Client.SendAsync(
            AuthApiHost.Anonymous(HttpMethod.Patch, "/auth/phone", PhoneBody), Cancellation);
        using var authenticatedResponse = await StartAsync(host, PhoneBody);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, authenticatedResponse.StatusCode);
        Assert.Single(host.Phones.Sms.Sent);
    }

    [Fact]
    public async Task Update_phone_answers_404_for_an_account_with_no_person_row()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.People.Contact.Contact = null;

        using var response = await StartAsync(host, PhoneBody);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(("not_found", AuthModuleMessages.NoPersonToChangePhoneFor), await ErrorAsync(response));
        Assert.Empty(host.Phones.Sms.Sent);
    }

    [Fact]
    public async Task Update_phone_texts_nothing_when_the_person_row_goes_away_before_the_flow_opens()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Phones.Flows.HasPerson = false;

        using var response = await StartAsync(host, PhoneBody);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(host.Phones.Sms.Sent);
    }

    // The flow is open before the send, so a refused text leaves a row that expires on its own.
    [Fact]
    public async Task Update_phone_answers_502_when_the_provider_would_not_take_the_message()
    {
        await using var host = await AuthApiHost.StartAsync();
        host.Phones.Sms.Delivery = SmsDelivery.Failed(SmsFailureReasons.HttpError, 422);

        using var response = await StartAsync(host, PhoneBody);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(("bad_gateway", AuthModuleMessages.PhoneChangeSendFailed), await ErrorAsync(response));
        Assert.NotNull(host.Phones.Flows.PendingChange);
    }

    [Fact]
    public async Task Confirm_answers_204_and_moves_the_callers_account_onto_the_new_number()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await StartedAsync(host);

        using var response = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal((AuthApiHost.CallerId, NewPhone), Assert.Single(host.Phones.Flows.WrittenPhones));
        Assert.Null(host.Phones.Flows.PendingChange);
    }

    // One message for every case, so a caller cannot tell a live flow from a dead or foreign one.
    [Theory]
    [InlineData("a wrong code", 1)]
    [InlineData("a flow id that names nothing", 0)]
    [InlineData("another account's flow", 0)]
    [InlineData("an expired flow", 0)]
    public async Task Confirm_refuses_with_one_message_and_charges_only_a_wrong_code(string refusal, int expectedAttempts)
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await StartedAsync(host);
        var flows = host.Phones.Flows;
        var body = refusal switch
        {
            "a wrong code" => Confirmation(flowId, Wrong(code)),
            "a flow id that names nothing" => Confirmation(Guid.NewGuid(), code),
            _ => Confirmation(flowId, code),
        };
        if (refusal == "another account's flow")
        {
            flows.Owner = Guid.NewGuid();
        }
        else if (refusal == "an expired flow")
        {
            flows.PendingChange = flows.PendingChange! with { ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1) };
        }

        using var response = await ConfirmAsync(host, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", AuthModuleMessages.InvalidContactChangeCode), await ErrorAsync(response));
        Assert.Equal(expectedAttempts, flows.PendingChange!.Attempts);
        Assert.Empty(flows.WrittenPhones);
    }

    [Fact]
    public async Task Confirm_stops_accepting_a_flow_once_its_attempts_are_spent()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await StartedAsync(host);

        for (var attempt = 0; attempt < ContactChangePolicy.MaxAttempts; attempt++)
        {
            using var wrongCodeResponse = await ConfirmAsync(host, Confirmation(flowId, Wrong(code)));
            Assert.Equal(HttpStatusCode.BadRequest, wrongCodeResponse.StatusCode);
        }

        using var correctCodeResponse = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.BadRequest, correctCodeResponse.StatusCode);
        Assert.Empty(host.Phones.Flows.WrittenPhones);
    }

    [Fact]
    public async Task Confirm_answers_404_when_the_person_row_went_away_mid_change()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await StartedAsync(host);
        host.Phones.Flows.HasPerson = false;

        using var response = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(("not_found", AuthModuleMessages.NoPersonToChangePhoneFor), await ErrorAsync(response));
    }

    // A restart or a concurrent confirm spent the flow after the charge, so this code redeems nothing.
    [Fact]
    public async Task Confirm_answers_the_same_400_when_the_flow_was_spent_after_the_charge()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await StartedAsync(host);
        host.Phones.Flows.LosesFlow = true;

        using var response = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", AuthModuleMessages.InvalidContactChangeCode), await ErrorAsync(response));
        Assert.Empty(host.Phones.Flows.WrittenPhones);
    }

    // The code was right, so the failed write must not leave the attempt charged.
    [Fact]
    public async Task Confirm_answers_500_and_refunds_the_attempt_when_the_write_fails()
    {
        await using var host = await AuthApiHost.StartAsync();
        var (flowId, code) = await StartedAsync(host);
        host.Phones.Flows.ConfirmFails = true;

        using var response = await ConfirmAsync(host, Confirmation(flowId, code));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(0, host.Phones.Flows.PendingChange!.Attempts);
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
    }

    // Same body for both, so the 401 is the guard running before binding, not an unreadable body.
    [Fact]
    public async Task Confirm_answers_401_before_it_validates_the_body()
    {
        const string Body = """{"flowId":"not-a-uuid","code":"12345"}""";
        await using var host = await AuthApiHost.StartAsync();

        using var anonymousResponse = await host.Client.SendAsync(
            AuthApiHost.Anonymous(HttpMethod.Post, "/auth/phone/confirm", Body), Cancellation);
        using var authenticatedResponse = await ConfirmAsync(host, Body);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, authenticatedResponse.StatusCode);
    }

    private static string Confirmation(Guid flowId, string code) =>
        $$"""{"flowId":"{{flowId}}","code":"{{code}}"}""";

    /// <summary>A different six-digit code.</summary>
    private static string Wrong(string code) =>
        code[0] == '9' ? $"8{code[1..]}" : $"9{code[1..]}";

    /// <summary>Starts a change and reads the code from the recorded SMS.</summary>
    private static async Task<(Guid FlowId, string Code)> StartedAsync(AuthApiHost host)
    {
        using var response = await StartAsync(host, PhoneBody);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        return ((await BodyAsync(response)).GetProperty("flowId").GetGuid(), host.Phones.Sms.LastCode());
    }

    private static Task<HttpResponseMessage> ConfirmAsync(AuthApiHost host, string body) =>
        host.Client.SendAsync(AuthApiHost.Authenticated(HttpMethod.Post, "/auth/phone/confirm", body), Cancellation);

    private static Task<HttpResponseMessage> StartAsync(AuthApiHost host, string body) =>
        host.Client.SendAsync(AuthApiHost.Authenticated(HttpMethod.Patch, "/auth/phone", body), Cancellation);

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
