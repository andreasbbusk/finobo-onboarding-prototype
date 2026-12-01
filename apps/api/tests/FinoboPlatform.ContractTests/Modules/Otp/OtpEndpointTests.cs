using System.Net;
using System.Text.Json;
using FinoboPlatform.Api.Http;
using FinoboPlatform.ContractTests.Http;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Sms;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Otp;

/// <summary>
/// The two OTP endpoints through the real pipeline, unguarded because the caller has no session:
/// the per-IP limit in <see cref="RateLimitingTests"/> and the per-number quota stand in.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OtpEndpointTests
{
    private const string SendPath = "/otp/send";

    private const string VerifyPath = "/otp/verify";

    private const string SendBody = $$"""{"phone":"{{OtpApiHost.Phone}}"}""";

    private const string UnverifiedPhone = "+4599887766";

    private const string PosthogDistinctId = "ph-1";

    private const string MarketingGranted = """{"consentType":"marketing_information","granted":true}""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The verify body <see cref="ContactBody"/> fills in.</summary>
    private const string ContactLeadTemplate = """
        {"code":"THE_CODE","lead":{"contact":{"firstName":"A","lastName":"B","email":"THE_EMAIL",
        "consents":[{"consentType":"marketing_information","granted":true}]}}}
        """;

    [Fact]
    public async Task Send_answers_200_with_a_challenge_token_when_the_message_goes_out()
    {
        await using var host = await OtpApiHost.StartAsync();

        using var response = await SendAsync(host);
        var body = await ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("sent").GetBoolean());
        Assert.NotEmpty(body.GetProperty("challengeToken").GetString()!);
        Assert.Equal(300, body.GetProperty("expiresInSeconds").GetInt32());
        Assert.Single(host.Sms.Sent);
    }

    [Fact]
    public async Task Send_answers_429_after_three_codes_for_the_same_number()
    {
        await using var host = await OtpApiHost.StartAsync();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var accepted = await SendAsync(host);
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        }

        using var refused = await SendAsync(host);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(
            ("too_many_requests", "Too many verification codes requested. Please wait before trying again."),
            await ErrorAsync(refused));
    }

    [Fact]
    public async Task Send_answers_500_when_the_provider_refuses_the_message()
    {
        await using var host = await OtpApiHost.StartAsync();
        host.Sms.Delivery = SmsDelivery.Failed(SmsFailureReasons.HttpError, 400);

        using var response = await SendAsync(host);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(("internal_error", "Failed to send verification code"), await ErrorAsync(response));
    }

    [Theory]
    [InlineData("{}", "an absent number")]
    [InlineData("""{"phone":null}""", "an explicit null")]
    [InlineData("""{"phone":"22334455"}""", "a national-format number")]
    [InlineData("""{"phone":"+4512345678"}""", "a short-code prefix")]
    [InlineData("""{"phone":"+4622334455"}""", "a non-Danish country code")]
    public async Task Send_answers_400_for(string body, string reason)
    {
        await using var host = await OtpApiHost.StartAsync();

        using var response = await host.Client.SendAsync(OtpApiHost.Post(SendPath, body), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Sms.Sent);
        Assert.NotEmpty(reason);
    }

    [Fact]
    public async Task Send_answers_400_to_an_unknown_key()
    {
        await using var host = await OtpApiHost.StartAsync();
        var body = $$"""{"phone":"{{OtpApiHost.Phone}}","bogus":1}""";

        using var response = await host.Client.SendAsync(OtpApiHost.Post(SendPath, body), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            ("bad_request", BadRequestException.RequestValidationFailed),
            await ErrorAsync(response));
        Assert.Empty(host.Sms.Sent);
    }

    [Fact]
    public async Task Verify_ignores_an_unknown_key_because_its_schema_is_not_strict()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);
        var body = $$"""{"code":"{{Code(host)}}","bogus":1}""";

        using var response = await host.Client.SendAsync(
            OtpApiHost.Post(VerifyPath, body, challenge), Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Send_trims_the_number_before_validating_and_before_sending()
    {
        await using var host = await OtpApiHost.StartAsync();

        using var response = await host.Client.SendAsync(
            OtpApiHost.Post(SendPath, $$"""{"phone":"  {{OtpApiHost.Phone}}  "}"""), Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OtpApiHost.Phone, Assert.Single(host.Sms.Sent).To);
    }

    [Fact]
    public async Task Verify_answers_200_with_a_phone_verified_token()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await VerifyAsync(host, Code(host), challenge);
        var body = await ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("verified").GetBoolean());
        Assert.NotEmpty(body.GetProperty("phoneVerifiedToken").GetString()!);
        Assert.Equal(3600, body.GetProperty("expiresInSeconds").GetInt32());
    }

    // The lead event fires on POST /onboarding/lead, where HubSpot gets the lead; verify only proves the number.
    [Fact]
    public async Task Verify_records_no_lead_event()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await VerifyAsync(host, Code(host), challenge, Lead(withAttribution: true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(host.Analytics.Captured);
    }

    [Fact]
    public async Task Verify_without_a_lead_records_nothing()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await VerifyAsync(host, Code(host), challenge);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(host.Analytics.Captured);
        Assert.Empty(host.HubSpotUpload.VerifiedPhones);
    }

    [Fact]
    public async Task Verify_queues_the_challenges_number_and_not_the_leads_under_marketing_consent()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await VerifyAsync(host, Code(host), challenge, LeadConsenting(MarketingGranted));
        var body = await ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["verified", "phoneVerifiedToken", "expiresInSeconds"], body.EnumerateObject().Select(member => member.Name));
        Assert.Equal(("aase@finobo.dk", OtpApiHost.Phone), Assert.Single(host.HubSpotUpload.VerifiedPhones));
    }

    [Theory]
    [InlineData("""{"consentType":"marketing_information","granted":false}""")]
    [InlineData("""{"consentType":"one_to_one","granted":true}""")]
    public async Task Verify_queues_no_number_without_marketing_consent_and_still_answers_200(string consent)
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await VerifyAsync(host, Code(host), challenge, LeadConsenting(consent));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(host.HubSpotUpload.VerifiedPhones);
    }

    // The right code, so the refusal cannot come from the code check.
    [Fact]
    public async Task Verify_answers_400_to_a_null_consent_decision()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await VerifyAsync(host, Code(host), challenge, LeadConsenting("null"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", BadRequestException.RequestValidationFailed), await ErrorAsync(response));
    }

    [Fact]
    public async Task Verify_answers_400_for_a_wrong_code_and_returns_a_refreshed_challenge()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await VerifyAsync(host, "9999", challenge, LeadConsenting(MarketingGranted));
        var error = (await ReadAsync(response)).GetProperty("error");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Invalid or expired verification code", error.GetProperty("message").GetString());
        Assert.NotEmpty(error.GetProperty("details").GetProperty("challengeToken").GetString()!);
        Assert.Empty(host.Analytics.Captured);
        Assert.Empty(host.HubSpotUpload.VerifiedPhones);
    }

    [Fact]
    public async Task Verify_answers_400_with_no_details_when_no_challenge_was_presented()
    {
        await using var host = await OtpApiHost.StartAsync();

        using var response = await VerifyAsync(host, "1234", challenge: null);
        var error = (await ReadAsync(response)).GetProperty("error");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Invalid or expired verification code", error.GetProperty("message").GetString());
        Assert.False(error.TryGetProperty("details", out _));
    }

    [Fact]
    public async Task Verify_answers_429_after_five_incorrect_attempts()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var refused = await VerifyAsync(host, "9999", challenge);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            challenge = await RefreshedChallengeAsync(refused);
        }

        using var locked = await VerifyAsync(host, "9999", challenge);

        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
        Assert.Equal(
            ("too_many_requests", "Too many incorrect attempts. Please request a new code."),
            await ErrorAsync(locked));
    }

    [Fact]
    public async Task Verify_answers_400_for_an_expired_challenge()
    {
        await using var host = await OtpApiHost.StartAsync();
        var expired = ScriptedOtpProofCodec.ChallengeFor(
            OtpApiHost.Phone, "1234", DateTimeOffset.UtcNow.AddMinutes(-1));

        using var response = await VerifyAsync(host, "1234", expired);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Invalid or expired verification code", (await ErrorAsync(response)).Message);
    }

    [Fact]
    public async Task Verify_accepts_the_same_challenge_while_it_is_still_live()
    {
        await using var host = await OtpApiHost.StartAsync();
        var live = ScriptedOtpProofCodec.ChallengeFor(
            OtpApiHost.Phone, "1234", DateTimeOffset.UtcNow.AddMinutes(1));

        using var response = await VerifyAsync(host, "1234", live);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("{}", "an absent code")]
    [InlineData("""{"code":"123"}""", "three digits")]
    [InlineData("""{"code":"12345"}""", "five digits")]
    [InlineData("""{"code":"1234","lead":{"contact":{"firstName":"A","lastName":"B","email":"nope","consents":[{"consentType":"marketing_information","granted":true}]}}}""", "an unparseable email")]
    [InlineData("""{"code":"1234","lead":{"contact":{"firstName":"A","lastName":"B","email":"a@b.dk","consents":[]}}}""", "an empty consent array")]
    [InlineData("""{"code":"1234","lead":{"contact":{"firstName":"A","lastName":"B","email":"a@b.dk","phone":"22334455","consents":[{"consentType":"marketing_information","granted":true}]}}}""", "a national-format lead phone")]
    public async Task Verify_answers_400_for(string body, string reason)
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await host.Client.SendAsync(
            OtpApiHost.Post(VerifyPath, body, challenge), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.NotEmpty(reason);
    }

    [Theory]
    [InlineData("""{"code":"1234","lead":null}""", "a null lead")]
    [InlineData(
        """{"code":"1234","lead":{"contact":{"firstName":"A","lastName":"B","email":"a@b.dk","consents":[{"consentType":"marketing_information","granted":true}]},"attribution":null}}""",
        "a null attribution block")]
    [InlineData(
        """{"code":"1234","lead":{"contact":{"firstName":"A","lastName":"B","email":"a@b.dk","consents":[{"consentType":"marketing_information","granted":true}]},"attribution":{"utmSource":null}}}""",
        "a null inside the attribution block")]
    [InlineData(
        """{"code":"1234","lead":{"contact":{"firstName":"A","lastName":"B","email":"a@b.dk","phone":null,"consents":[{"consentType":"marketing_information","granted":true}]}}}""",
        "a null lead phone")]
    public async Task Verify_answers_400_to_an_explicit_null_on_an_optional_key(string body, string reason)
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await host.Client.SendAsync(
            OtpApiHost.Post(VerifyPath, body, challenge), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            ("bad_request", BadRequestException.RequestValidationFailed),
            await ErrorAsync(response));
        Assert.NotEmpty(reason);
    }

    [Theory]
    [InlineData("""{"code":"CODE"}""", "no lead at all")]
    [InlineData(
        """{"code":"CODE","lead":{"contact":{"firstName":"A","lastName":"B","email":"a@b.dk","consents":[{"consentType":"marketing_information","granted":true}]}}}""",
        "no attribution block and no lead phone")]
    [InlineData(
        """{"code":"CODE","lead":{"contact":{"firstName":"A","lastName":"B","email":"a@b.dk","consents":[{"consentType":"marketing_information","granted":true}]},"attribution":{}}}""",
        "an attribution block with no members")]
    public async Task Verify_accepts_the_same_optional_keys_when_they_are_absent(string body, string reason)
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await host.Client.SendAsync(
            OtpApiHost.Post(VerifyPath, body.Replace("CODE", Code(host), StringComparison.Ordinal), challenge),
            Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEmpty(reason);
    }

    [Theory]
    [InlineData("a@b", "no top-level domain")]
    [InlineData("a@b.dk.", "a trailing dot")]
    public async Task Verify_rejects_a_lead_email_the_contract_rejects(string email, string reason)
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await host.Client.SendAsync(
            OtpApiHost.Post(VerifyPath, ContactBody(Code(host), email), challenge), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            ("bad_request", BadRequestException.RequestValidationFailed),
            await ErrorAsync(response));
        Assert.NotEmpty(reason);
    }

    [Fact]
    public async Task Verify_accepts_a_lead_email_the_contract_accepts()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await host.Client.SendAsync(
            OtpApiHost.Post(VerifyPath, ContactBody(Code(host), "aase@finobo.dk"), challenge), Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Verify_accepts_a_plus_lead_address_that_create_account_refuses()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await host.Client.SendAsync(
            OtpApiHost.Post(VerifyPath, ContactBody(Code(host), PlusAddressCases.ForeignPlusAddress), challenge),
            Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_body_that_fails_validation_costs_no_attempt()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        for (var attempt = 0; attempt < 6; attempt++)
        {
            using var refused = await host.Client.SendAsync(
                OtpApiHost.Post(VerifyPath, """{"code":"12345"}""", challenge), Cancellation);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        using var accepted = await VerifyAsync(host, Code(host), challenge);

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task Verify_accepts_a_lead_consent_named_by_its_wire_value()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);

        using var response = await VerifyAsync(host, Code(host), challenge, Lead(withAttribution: false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Verify_refuses_a_lead_consent_named_by_its_clr_member()
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = await IssueAsync(host);
        var body = """
            {"code":"1234","lead":{"contact":{"firstName":"A","lastName":"B","email":"a@b.dk",
            "consents":[{"consentType":"MarketingInformation","granted":true}]}}}
            """;

        using var response = await host.Client.SendAsync(
            OtpApiHost.Post(VerifyPath, body, challenge), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// A verify body whose lead carries the address under test, filled by placeholder because the body
    /// ends in three closing braces, which an interpolated raw string cannot hold.
    /// </summary>
    private static string ContactBody(string code, string email) =>
        ContactLeadTemplate
            .Replace("THE_CODE", code, StringComparison.Ordinal)
            .Replace("THE_EMAIL", email, StringComparison.Ordinal);

    private static string Lead(bool withAttribution) =>
        LeadWith(withAttribution ? ""","attribution":{"utmSource":"google"}""" : ""","attribution":{}""");

    /// <param name="attribution">The lead's tail after the contact, starting with its comma.</param>
    private static string LeadWith(string attribution) =>
        $$"""
            {"contact":{"firstName":"Åse","lastName":"Bjørnholm","email":"aase@finobo.dk",
            "phone":"{{OtpApiHost.Phone}}",
            "consents":[{"consentType":"customer_service_communication","granted":true}]}{{attribution}}}
            """;

    /// <param name="consent">The lead's one consent decision, as JSON.</param>
    private static string LeadConsenting(string consent) =>
        $$$"""
            {"contact":{"firstName":"Åse","lastName":"Bjørnholm","email":"aase@finobo.dk",
            "phone":"{{{UnverifiedPhone}}}","consents":[{{{consent}}}]}}
            """;

    private static string Code(OtpApiHost host) => host.Sms.LastCode();

    private static Task<HttpResponseMessage> SendAsync(OtpApiHost host) =>
        host.Client.SendAsync(OtpApiHost.Post(SendPath, SendBody), Cancellation);

    private static async Task<string> IssueAsync(OtpApiHost host)
    {
        using var response = await SendAsync(host);

        return (await ReadAsync(response)).GetProperty("challengeToken").GetString()!;
    }

    private static Task<HttpResponseMessage> VerifyAsync(
        OtpApiHost host,
        string code,
        string? challenge,
        string? lead = null,
        bool withPosthogIds = true)
    {
        var body = lead is null
            ? $$"""{"code":"{{code}}"}"""
            : $$"""{"code":"{{code}}","lead":{{lead}}}""";

        var request = OtpApiHost.Post(VerifyPath, body, challenge);

        // As the web tier forwards them for a caller with statistics consent.
        if (withPosthogIds)
        {
            request.Headers.Add(PlatformHeaders.PosthogDistinctId, PosthogDistinctId);
            request.Headers.Add(PlatformHeaders.PosthogSessionId, "session-1");
        }

        return host.Client.SendAsync(request, Cancellation);
    }

    private static async Task<string> RefreshedChallengeAsync(HttpResponseMessage response) =>
        (await ReadAsync(response))
            .GetProperty("error").GetProperty("details").GetProperty("challengeToken").GetString()!;

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation)).RootElement.Clone();

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        var error = (await ReadAsync(response)).GetProperty("error");

        return (error.GetProperty("code").GetString()!, error.GetProperty("message").GetString()!);
    }
}
