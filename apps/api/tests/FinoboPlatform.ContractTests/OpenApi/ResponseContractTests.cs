using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FinoboPlatform.Api.OpenApi.ResponseValidation;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using Xunit;

namespace FinoboPlatform.ContractTests.OpenApi;

/// <summary>
/// Architecture rule 6 for responses: every endpoint's body is asserted against the
/// schema the committed document publishes for it. ASP.NET Core has no per-request
/// response validator, so this is what supplies the guarantee. The committed document
/// rather than the in-process one, because that file is what
/// <c>packages/api-contracts</c> generates from, so this asserts the response a client
/// would parse.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed partial class ResponseContractTests
{
    private const string NotFoundEnvelope =
        """{"error":{"code":"not_found","message":"Route not found"}}""";

    private const string LoginBody = """{"email":"kunde@finobo.dk","password":"super-secret"}""";

    private const string SignUpBody =
        """{"email":"kunde@finobo.dk","first_name":"Test","last_name":"Bruger"}""";

    private const string InviteSignUpBody = $$"""{"inviteToken":"{{AuthApiHost.LiveInviteToken}}","last_name":"Holm"}""";

    private const string EmailBody = """{"email":"kunde@finobo.dk"}""";

    private const string PhoneBody = """{"phone":"+4522334455"}""";

    private const string RefreshBody = """{"refreshToken":"a-refresh-token"}""";

    private const string PasswordBody = """{"password":"new-password-123","confirm":"new-password-123"}""";

    private const string RegistrationBody =
        """
        {"property":{"address":"Njalsgade 21","zipCode":2300,"city":"København S","propertyType":"Ejerlejlighed",
         "squareMeters":95,"estimatedValue":3500000,"estimatedValueSignal":"avm","bbrNumber":"BBR-12345678"},
         "goals":[{"kind":"renovation"}],
         "loans":[{"category":"realkredit","remainingDebt":2500000,"interestRate":4.5,"remainingTermYears":25,
           "rateType":"fast","repayment":"afdrag"}],
         "contact":{"firstName":"Test","lastName":"Bruger","email":"ny.kunde@finobo.dk","phone":"+4522334455",
          "consents":[{"consentType":"customer_service_communication","granted":true}]}}
        """;

    private const string EconomicCheckBody =
        """
        {"acceptedEconomicCheck":true,"email":"ny.kunde@finobo.dk",
         "consents":[{"consentType":"marketing_information","granted":true}],
         "result":{"monthlySavings":1200,"yearlySavings":14400,"debtReduction":50000,
         "freeEquity":250000,"newMonthlyPayment":9000}}
        """;

    private const string LeadBody =
        """
        {"contact":{"firstName":"Test","lastName":"Bruger","email":"ny.kunde@finobo.dk",
         "consents":[{"consentType":"customer_service_communication","granted":true}]}}
        """;

    private const string BookingBody =
        """
        {"firstName":"Test","lastName":"Bruger","email":"ny.kunde@finobo.dk","startsAt":"2026-11-03T10:00:00+01:00",
         "consents":[{"consentType":"marketing_information","granted":true}]}
        """;

    /// <summary>
    /// One row per documented operation the application can answer with nothing
    /// configured; an endpoint needing a credential or a store goes in
    /// <see cref="GuardedEndpoints"/>. <c>OpenApiDocumentTests</c> compares these lists
    /// against the document as sets, so a forgotten row fails rather than shipping an
    /// endpoint with no rule-6 coverage.
    /// </summary>
    private static readonly (string OperationId, string Method, string Path, string? Body, int Status)[] Endpoints =
    [
        ("getHealth", "GET", "/health", null, 200),
        ("submitLead", "POST", "/onboarding/lead", LeadBody, 204),
    ];

    /// <summary>
    /// The same, for the operations behind a guard: they run on
    /// <see cref="PersonApiHost"/>, against the committed document's schemas still.
    /// </summary>
    private static readonly (string OperationId, string Method, string Path, string? Body)[] GuardedEndpoints =
    [
        ("getPerson", "GET", "/person", null),
        ("updatePerson", "PATCH", "/person", """{"first_name":"Åse"}"""),
        ("getConsents", "GET", "/person/consents", null),
        ("updateConsent", "PUT", "/person/consents/marketing_information", """{"granted":true}"""),
        ("getPersonEconomy", "GET", $"/person/{ScriptedHouseholdRepository.SecondAdultPersonId}/economy", null),
        ("getPersonEconomyHistory", "GET", $"/person/{ScriptedHouseholdRepository.SecondAdultPersonId}/economy/history", null),
    ];

    /// <summary>
    /// The same, for the two pre-account operations: they run on
    /// <see cref="OtpApiHost"/>, against the committed document's schemas still.
    /// </summary>
    private static readonly (string OperationId, string Path, string Body)[] OtpEndpoints =
    [
        ("sendOtp", "/otp/send", """{"phone":"+4522334455"}"""),
        ("verifyOtp", "/otp/verify", """{"code":"1234"}"""),
    ];

    /// <summary>
    /// The same, for the two address operations: they run on
    /// <see cref="AddressApiHost"/>, against the committed document's schemas still.
    /// </summary>
    private static readonly (string OperationId, string Method, string Path, string? Body)[] AddressEndpoints =
    [
        ("searchAddress", "GET", "/address/search?query=njalsgade", null),
        ("enrichAddress", "POST", "/address/enrich", """{"slug":"njalsgade-21-2300-kobenhavn-s"}"""),
    ];

    /// <summary>
    /// The same, on <see cref="AuthApiHost"/>, for the auth operations that need no flow started
    /// first. One publishes no body, see <see cref="AssertNoPublishedBody"/>.
    /// </summary>
    private static readonly AuthCase[] AuthEndpoints =
    [
        new("login", "POST", "/auth/login", LoginBody, AuthCredential.None, 200),
        new("signup", "POST", "/auth/signup", SignUpBody, AuthCredential.None, 202),
        new("signupWithInvite", "POST", "/auth/signup/invite", InviteSignUpBody, AuthCredential.None, 202),
        new("forgotPassword", "POST", "/auth/forgot-password", EmailBody, AuthCredential.None, 202),
        new("refresh", "POST", "/auth/refresh", RefreshBody, AuthCredential.None, 200),
        new("me", "GET", "/auth/me", null, AuthCredential.Session, 200),
        new("signOutAll", "POST", "/auth/signout/all", null, AuthCredential.Session, 204),
        new("updateEmail", "PATCH", "/auth/email", EmailBody, AuthCredential.Session, 202),
        new("updatePhone", "PATCH", "/auth/phone", PhoneBody, AuthCredential.Session, 202),
        new("updatePassword", "PATCH", "/auth/password", PasswordBody, AuthCredential.Session, 200),
    ];

    /// <summary>The operations whose only published response needs a registration open first.</summary>
    internal static readonly string[] RegistrationEndpoints = ["confirmSignUp", "verifyEmail"];

    /// <summary>
    /// The same, for the onboarding operations, on
    /// <see cref="OnboardingApiHost"/>. One answers 204 and publishes no body, so its
    /// row asserts the mirror-image question instead.
    /// </summary>
    private static readonly OnboardingCase[] OnboardingEndpoints =
    [
        new("calculateRefinancing", "POST", "/onboarding/calculate", RefinancingCalculatorBodies.Valid, OnboardingCredential.PhoneVerifiedProof, 200),
        new("createAccount", "POST", "/onboarding/create-account", RegistrationBody, OnboardingCredential.PhoneVerifiedProof, 202),
        new("getResult", "GET", "/onboarding/result", null, OnboardingCredential.Session, 200),
        new("acceptEconomicCheck", "POST", "/onboarding/economic-check", EconomicCheckBody, OnboardingCredential.PhoneVerifiedProof, 204),
        new("listBanks", "GET", "/onboarding/banks", null, OnboardingCredential.None, 200),
        new("estimateFixedExpenses", "POST", "/onboarding/fixed-expenses-estimate", """{"household":{"adults":2,"children":2},"income":{"firstAdultGrossMonthlySalary":50000,"secondAdultGrossMonthlySalary":26000}}""", OnboardingCredential.None, 200),
    ];

    /// <summary>The one onboarding operation whose response needs a registration open first.</summary>
    internal static readonly string[] ConfirmAccountEndpoints = ["confirmAccount"];

    /// <summary>The same, for the signed-in calculator, on <see cref="CalculatorsApiHost"/>.</summary>
    private static readonly (string OperationId, string Path, string Body)[] CalculatorEndpoints =
    [
        ("refinancingCalculator", "/calculators/refinancing", RefinancingCalculatorBodies.Valid),
    ];

    /// <summary>
    /// The same, for the dashboard's one operation, on <see cref="DashboardApiHost"/> —
    /// a list of one so that a second dashboard endpoint costs one line.
    /// </summary>
    private static readonly string[] DashboardEndpoints = ["getDashboard"];

    /// <summary>
    /// The household's four operations. The schema comparison GETs <c>/household</c> for
    /// every row — a real 200 body, and <c>GetHouseholdResponse</c> for all four — so it
    /// is not vacuous. The writes themselves are exercised in
    /// <see cref="FinoboPlatform.ContractTests.Modules.Household.HouseholdLinkTests"/>,
    /// <see cref="FinoboPlatform.ContractTests.Modules.Household.HouseholdUnlinkTests"/> and
    /// <see cref="FinoboPlatform.ContractTests.Modules.Household.HouseholdPersonRequestValidationTests"/>.
    /// </summary>
    private static readonly string[] HouseholdEndpoints =
        ["getHousehold", "linkHouseholdPerson", "unlinkHouseholdPerson", "updateHouseholdPerson"];

    /// <summary>
    /// The four invite/leave writes on <see cref="HouseholdApiHost"/>: each is a 204
    /// with no body, see <see cref="AssertNoPublishedBody"/>. Leave calls
    /// <see cref="GiveSecondAdultALogin"/> first, or the fixture's only adult answers 400.
    /// The landing lookup is <see cref="Household_invite_landing_response_matches_its_published_schema"/>.
    /// </summary>
    private static readonly (string OperationId, string Method, string Path, string? Body)[] HouseholdInviteEndpoints =
    [
        ("createHouseholdInvite", "POST", "/household/invite", """{"email":"partner@finobo.dk","first_name":"Ane"}"""),
        ("revokeHouseholdInvite", "DELETE", "/household/invite", null),
        ("acceptHouseholdInvite", "POST", "/household/invite/accept", $$"""{"token":"{{ScriptedHouseholdRepository.RawInviteToken}}"}"""),
        ("leaveHousehold", "POST", "/household/leave", null),
    ];

    /// <summary>The two auth operations whose answer needs a started email change first.</summary>
    private static readonly string[] ConfirmEmailChangeEndpoints = ["confirmCurrentEmail", "confirmEmailChange"];

    /// <summary>The auth operation whose answer needs a started phone change first.</summary>
    private static readonly string[] ConfirmPhoneChangeEndpoints = ["confirmPhoneChange"];

    public static TheoryData<string, string, string, string?, int> Cases
    {
        get
        {
            var cases = new TheoryData<string, string, string, string?, int>();
            foreach (var (operationId, method, path, body, status) in Endpoints)
            {
                cases.Add(operationId, method, path, body, status);
            }

            return cases;
        }
    }

    public static TheoryData<string, string, string, string?> GuardedCases
    {
        get
        {
            var cases = new TheoryData<string, string, string, string?>();
            foreach (var (operationId, method, path, body) in GuardedEndpoints)
            {
                cases.Add(operationId, method, path, body);
            }

            return cases;
        }
    }

    public static TheoryData<string, string, string> OtpCases
    {
        get
        {
            var cases = new TheoryData<string, string, string>();
            foreach (var (operationId, path, body) in OtpEndpoints)
            {
                cases.Add(operationId, path, body);
            }

            return cases;
        }
    }

    public static TheoryData<string, string, string, string?> AddressCases
    {
        get
        {
            var cases = new TheoryData<string, string, string, string?>();
            foreach (var (operationId, method, path, body) in AddressEndpoints)
            {
                cases.Add(operationId, method, path, body);
            }

            return cases;
        }
    }

    public static TheoryData<string, string, string, string?, AuthCredential, int> AuthCases
    {
        get
        {
            var cases = new TheoryData<string, string, string, string?, AuthCredential, int>();
            foreach (var (operationId, method, path, body, credential, status) in AuthEndpoints)
            {
                cases.Add(operationId, method, path, body, credential, status);
            }

            return cases;
        }
    }

    /// <summary>The reset confirmation, whose own case starts a flow first.</summary>
    internal static readonly string[] PasswordResetEndpoints = ["confirmPasswordReset"];

    /// <summary>The operation ids the covered case lists cover.</summary>
    internal static IReadOnlyList<string> CoveredOperationIds =>
    [
        .. Endpoints.Select(endpoint => endpoint.OperationId),
        .. GuardedEndpoints.Select(endpoint => endpoint.OperationId),
        .. OtpEndpoints.Select(endpoint => endpoint.OperationId),
        .. AddressEndpoints.Select(endpoint => endpoint.OperationId),
        .. AuthEndpoints.Select(endpoint => endpoint.OperationId),
        .. OnboardingEndpoints.Select(endpoint => endpoint.OperationId),
        .. CalculatorEndpoints.Select(endpoint => endpoint.OperationId),
        .. DashboardEndpoints,
        .. HouseholdEndpoints,
        .. HouseholdInviteEndpoints.Select(endpoint => endpoint.OperationId),
        "resolveHouseholdInvite",
        "getMeetingSlots",
        "bookMeeting",
        .. ConfirmEmailChangeEndpoints,
        .. ConfirmPhoneChangeEndpoints,
        .. RegistrationEndpoints,
        .. PasswordResetEndpoints,
        .. ConfirmAccountEndpoints,
        .. StubEndpoints.Select(endpoint => endpoint.OperationId),
    ];

    public static TheoryData<string, string, string> CalculatorCases
    {
        get
        {
            var cases = new TheoryData<string, string, string>();
            foreach (var (operationId, path, body) in CalculatorEndpoints)
            {
                cases.Add(operationId, path, body);
            }

            return cases;
        }
    }

    public static TheoryData<string, string, string, string?, OnboardingCredential, int> OnboardingCases
    {
        get
        {
            var cases = new TheoryData<string, string, string, string?, OnboardingCredential, int>();
            foreach (var (operationId, method, path, body, credential, status) in OnboardingEndpoints)
            {
                cases.Add(operationId, method, path, body, credential, status);
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Response_matches_its_published_schema(
        string operationId,
        string method,
        string path,
        string? requestBody,
        int expectedStatus)
    {
        await using var host = PlatformApiHost.Start();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (requestBody is not null)
        {
            request.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");
        }

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expectedStatus, (int)response.StatusCode);

        if (expectedStatus is 204)
        {
            AssertNoPublishedBody(operationId, expectedStatus, body);
            return;
        }

        Assert.Empty(ViolationsOf(operationId, expectedStatus, body));
    }

    [Theory]
    [MemberData(nameof(GuardedCases))]
    public async Task Guarded_response_matches_its_published_schema(
        string operationId,
        string method,
        string path,
        string? requestBody)
    {
        await using var host = await PersonApiHost.StartAsync();
        using var request = PersonApiHost.Authenticated(new HttpMethod(method), path);
        if (requestBody is not null)
        {
            request.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");
        }

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf(operationId, 200, body));
    }

    [Theory]
    [MemberData(nameof(OtpCases))]
    public async Task Otp_response_matches_its_published_schema(
        string operationId,
        string path,
        string requestBody)
    {
        await using var host = await OtpApiHost.StartAsync();
        var challenge = ScriptedOtpProofCodec.ChallengeFor(
            OtpApiHost.Phone, "1234", DateTimeOffset.UtcNow.AddMinutes(5));

        using var request = OtpApiHost.Post(path, requestBody, challenge);
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf(operationId, 200, body));
    }

    [Theory]
    [MemberData(nameof(AddressCases))]
    public async Task Address_response_matches_its_published_schema(
        string operationId,
        string method,
        string path,
        string? requestBody)
    {
        await using var host = await AddressApiHost.StartAsync();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (requestBody is not null)
        {
            request.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");
        }

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf(operationId, 200, body));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"status":42}""")]
    public void A_body_that_breaks_the_schema_is_rejected(string body)
    {
        Assert.NotEmpty(ViolationsOf("getHealth", 200, body));
    }

    [Fact]
    public async Task A_response_that_drifts_from_its_schema_fails_the_request()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await host.Client.GetAsync(
            OpenApiProbes.MismatchedResponsePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task A_response_that_breaks_a_format_fails_the_request()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await host.Client.GetAsync(
            OpenApiProbes.BadFormatResponsePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task An_inline_format_is_asserted_too()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await host.Client.GetAsync(
            OpenApiProbes.BadInlineFormatResponsePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task A_response_that_grew_a_field_fails_the_request()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await host.Client.GetAsync(
            OpenApiProbes.GrownResponsePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task An_aborted_request_is_not_checked_against_its_schema()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await host.Client.GetAsync(
            OpenApiProbes.AbortedResponsePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task An_empty_body_on_a_request_that_was_not_aborted_fails_the_request()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await host.Client.GetAsync(
            OpenApiProbes.EmptyResponsePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task A_response_that_matches_its_schema_passes_through_untouched()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await host.Client.GetAsync(
            OpenApiProbes.MatchingResponsePath, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"status":"ok"}""", body);
    }

    [Fact]
    public async Task An_unmatched_route_still_gets_the_error_envelope()
    {
        await using var host = PlatformApiHost.Start();

        using var response = await host.Client.GetAsync("/nothing-here", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(NotFoundEnvelope, body);
    }

    [Theory]
    [MemberData(nameof(AuthCases))]
    public async Task Auth_response_matches_its_published_schema(
        string operationId,
        string method,
        string path,
        string? requestBody,
        AuthCredential credential,
        int expectedStatus)
    {
        await using var host = await AuthApiHost.StartAsync();
        using var request = AuthApiHost.Requesting(new HttpMethod(method), path, requestBody, credential);

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expectedStatus, (int)response.StatusCode);

        if (expectedStatus is 204)
        {
            AssertNoPublishedBody(operationId, expectedStatus, body);
            return;
        }

        Assert.Empty(ViolationsOf(operationId, expectedStatus, body));
    }

    [Theory]
    [MemberData(nameof(OnboardingCases))]
    public async Task Onboarding_response_matches_its_published_schema(
        string operationId,
        string method,
        string path,
        string? requestBody,
        OnboardingCredential credential,
        int expectedStatus)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        using var request = credential switch
        {
            OnboardingCredential.PhoneVerifiedProof => OnboardingApiHost.Proved(new HttpMethod(method), path, requestBody),
            OnboardingCredential.Session => OnboardingApiHost.Authenticated(new HttpMethod(method), path),
            OnboardingCredential.None => OnboardingApiHost.Anonymous(new HttpMethod(method), path, requestBody),
            _ => throw new ArgumentOutOfRangeException(nameof(credential), credential, "Unmapped onboarding credential."),
        };

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expectedStatus, (int)response.StatusCode);

        if (expectedStatus is 204)
        {
            AssertNoPublishedBody(operationId, expectedStatus, body);
            return;
        }

        Assert.Empty(ViolationsOf(operationId, expectedStatus, body));
    }

    [Theory]
    [MemberData(nameof(CalculatorCases))]
    public async Task Calculator_response_matches_its_published_schema(
        string operationId,
        string path,
        string requestBody)
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        using var request = CalculatorsApiHost.Authenticated(HttpMethod.Post, path, requestBody);

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf(operationId, 200, body));
    }

    public static TheoryData<string> DashboardCases
    {
        get
        {
            var cases = new TheoryData<string>();
            foreach (var operationId in DashboardEndpoints)
            {
                cases.Add(operationId);
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(DashboardCases))]
    public async Task Dashboard_response_matches_its_published_schema(string operationId)
    {
        await using var host = await DashboardApiHost.StartAsync();
        using var request = DashboardApiHost.Authenticated();

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf(operationId, 200, body));
    }

    public static TheoryData<string> ConfirmEmailChangeCases
    {
        get
        {
            var cases = new TheoryData<string>();
            foreach (var operationId in ConfirmEmailChangeEndpoints)
            {
                cases.Add(operationId);
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(ConfirmEmailChangeCases))]
    public async Task Confirm_email_change_response_matches_its_published_schema(string operationId)
    {
        await using var host = await AuthApiHost.StartAsync();
        var flowId = await StartedEmailChangeAsync(host);

        var (path, expected) = operationId == "confirmCurrentEmail"
            ? ("/auth/email/confirm-current", 202)
            : ("/auth/email/confirm", 204);

        if (expected is 204)
        {
            using var currentStepResponse = await ConfirmEmailStepAsync(host, "/auth/email/confirm-current", flowId);
            Assert.Equal(202, (int)currentStepResponse.StatusCode);
        }

        using var response = await ConfirmEmailStepAsync(host, path, flowId);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, (int)response.StatusCode);
        AssertNoPublishedBody(operationId, expected, body);
    }

    [Fact]
    public async Task Confirm_phone_change_response_matches_its_published_schema()
    {
        await using var host = await AuthApiHost.StartAsync();
        using var startRequest = AuthApiHost.Authenticated(HttpMethod.Patch, "/auth/phone", PhoneBody);
        using var startResponse = await host.Client.SendAsync(startRequest, TestContext.Current.CancellationToken);
        Assert.Equal(202, (int)startResponse.StatusCode);

        using var request = AuthApiHost.Authenticated(
            HttpMethod.Post,
            "/auth/phone/confirm",
            $$"""{"flowId":"{{host.Phones.Flows.PendingChange!.Id}}","code":"{{host.Phones.Sms.LastCode()}}"}""");
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(204, (int)response.StatusCode);
        AssertNoPublishedBody(ConfirmPhoneChangeEndpoints[0], 204, body);
    }

    [Theory]
    [MemberData(nameof(RegistrationCases))]
    public async Task Registration_response_matches_its_published_schema(string operationId)
    {
        await using var host = await AuthApiHost.StartAsync();
        var flowId = await StartedRegistrationAsync(host);

        var (path, body, expected) = operationId switch
        {
            "confirmSignUp" => ("/auth/signup/confirm", $$"""{"flowId":"{{flowId}}","code":"12345678"}""", 201),
            _ => ("/auth/verify-email", $$"""{"flowId":"{{flowId}}"}""", 204),
        };

        using var request = AuthApiHost.Anonymous(HttpMethod.Post, path, body);
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var answered = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, (int)response.StatusCode);

        if (expected is 204)
        {
            AssertNoPublishedBody(operationId, expected, answered);
            return;
        }

        Assert.Empty(ViolationsOf(operationId, expected, answered));
    }

    [Fact]
    public async Task Confirm_password_reset_response_matches_its_published_schema()
    {
        await using var host = await AuthApiHost.StartAsync();
        var flowId = await StartedPasswordResetAsync(host);

        using var request = AuthApiHost.Anonymous(
            HttpMethod.Post,
            "/auth/forgot-password/confirm",
            $$"""{"flowId":"{{flowId}}","code":"12345678","password":"Nyt-Kodeord-1","confirm":"Nyt-Kodeord-1"}""");
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var answered = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf("confirmPasswordReset", 200, answered));
    }

    /// <summary>The registration operations, as theory rows.</summary>
    public static TheoryData<string> RegistrationCases
    {
        get
        {
            var cases = new TheoryData<string>();
            foreach (var operationId in RegistrationEndpoints)
            {
                cases.Add(operationId);
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(ConfirmAccountCases))]
    public async Task Confirm_account_response_matches_its_published_schema(string operationId)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var start = OnboardingApiHost.Proved(
            HttpMethod.Post, "/onboarding/create-account", RegistrationBody);
        using var started = await host.Client.SendAsync(start, TestContext.Current.CancellationToken);

        Assert.Equal(202, (int)started.StatusCode);

        using var payload = JsonDocument.Parse(
            await started.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var flowId = payload.RootElement.GetProperty("flowId").GetGuid();

        using var request = OnboardingApiHost.Proved(
            HttpMethod.Post,
            "/onboarding/confirm-account",
            $$"""{"flowId":"{{flowId}}","code":"12345678"}""");
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(201, (int)response.StatusCode);
        Assert.Empty(ViolationsOf(operationId, 201, body));
    }

    /// <summary>The one confirm-account operation, as a theory row.</summary>
    public static TheoryData<string> ConfirmAccountCases
    {
        get
        {
            var cases = new TheoryData<string>();
            foreach (var operationId in ConfirmAccountEndpoints)
            {
                cases.Add(operationId);
            }

            return cases;
        }
    }

    /// <summary>An open registration, whose id both the confirm and the resend present.</summary>
    private static async Task<Guid> StartedRegistrationAsync(AuthApiHost host)
    {
        using var start = AuthApiHost.Anonymous(HttpMethod.Post, "/auth/signup", SignUpBody);
        using var started = await host.Client.SendAsync(start, TestContext.Current.CancellationToken);

        Assert.Equal(202, (int)started.StatusCode);

        using var payload = JsonDocument.Parse(
            await started.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return payload.RootElement.GetProperty("flowId").GetGuid();
    }

    /// <summary>An open reset, whose id the start answered with.</summary>
    private static async Task<Guid> StartedPasswordResetAsync(AuthApiHost host)
    {
        using var start = AuthApiHost.Anonymous(HttpMethod.Post, "/auth/forgot-password", EmailBody);
        using var started = await host.Client.SendAsync(start, TestContext.Current.CancellationToken);

        Assert.Equal(202, (int)started.StatusCode);

        using var payload = JsonDocument.Parse(
            await started.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return payload.RootElement.GetProperty("flowId").GetGuid();
    }

    /// <summary>Starts a change and returns its flow id.</summary>
    private static async Task<Guid> StartedEmailChangeAsync(AuthApiHost host)
    {
        using var start = AuthApiHost.Authenticated(HttpMethod.Patch, "/auth/email", EmailBody);
        using var started = await host.Client.SendAsync(start, TestContext.Current.CancellationToken);

        Assert.Equal(202, (int)started.StatusCode);

        using var payload = JsonDocument.Parse(
            await started.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return payload.RootElement.GetProperty("flowId").GetGuid();
    }

    /// <summary>Presents the code from the last mail, the one the step at <paramref name="path"/> redeems.</summary>
    private static async Task<HttpResponseMessage> ConfirmEmailStepAsync(AuthApiHost host, string path, Guid flowId)
    {
        var code = SixDigits().Match(host.Emails.Mail.Sent[^1].Html).Value;
        using var request = AuthApiHost.Authenticated(
            HttpMethod.Post,
            path,
            $$"""{"flowId":"{{flowId}}","code":"{{code}}"}""");

        return await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [GeneratedRegex(@"\d{6}")]
    private static partial Regex SixDigits();

    public static TheoryData<string> HouseholdCases
    {
        get
        {
            var cases = new TheoryData<string>();
            foreach (var operationId in HouseholdEndpoints)
            {
                cases.Add(operationId);
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(HouseholdCases))]
    public async Task Household_response_matches_its_published_schema(string operationId)
    {
        await using var host = await HouseholdApiHost.StartAsync();
        using var request = HouseholdApiHost.Authenticated();

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf(operationId, 200, body));
    }

    public static TheoryData<string, string, string, string?> HouseholdInviteCases
    {
        get
        {
            var cases = new TheoryData<string, string, string, string?>();
            foreach (var (operationId, method, path, body) in HouseholdInviteEndpoints)
            {
                cases.Add(operationId, method, path, body);
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(HouseholdInviteCases))]
    public async Task Household_invite_response_matches_its_published_schema(
        string operationId,
        string method,
        string path,
        string? requestBody)
    {
        await using var host = await HouseholdApiHost.StartAsync();

        if (operationId == "leaveHousehold")
        {
            GiveSecondAdultALogin(host);
        }

        using var request = HouseholdApiHost.Authenticated(new HttpMethod(method), path);
        if (requestBody is not null)
        {
            request.Content = new StringContent(requestBody, Encoding.UTF8, "application/json");
        }

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(204, (int)response.StatusCode);
        AssertNoPublishedBody(operationId, 204, body);
    }

    /// <summary>A logged-in second adult, as an earlier accept would leave.</summary>
    private static void GiveSecondAdultALogin(HouseholdApiHost host)
    {
        var household = host.Repository.Household!;
        var members = household.Members.ToList();
        var index = members.FindIndex(member => member.PersonId == ScriptedHouseholdRepository.SecondAdultPersonId);
        members[index] = members[index] with { HasLogin = true };

        host.Repository.Household = household with { Members = members };
    }

    [Fact]
    public async Task Household_invite_landing_response_matches_its_published_schema()
    {
        await using var host = await HouseholdApiHost.StartAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/household/invite?token={ScriptedHouseholdRepository.RawInviteToken}");

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf("resolveHouseholdInvite", 200, body));
    }

    [Fact]
    public async Task Slots_response_matches_its_published_schema()
    {
        await using var host = MeetingsApiHost.Start();

        using var response = await host.Client.GetAsync("/meetings/slots?monthOffset=1", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf("getMeetingSlots", 200, body));
    }

    [Fact]
    public async Task Booking_response_matches_its_published_schema()
    {
        await using var host = MeetingsApiHost.Start();
        using var request = OnboardingApiHost.Proved(HttpMethod.Post, "/meetings/book", BookingBody);

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Empty(ViolationsOf("bookMeeting", 200, body));
    }

    private static IReadOnlyList<string> ViolationsOf(string operationId, int statusCode, string body)
    {
        var document = JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument))!.AsObject();
        var contract = ResponseContract.FromDocument(document);

        Assert.True(
            contract.TryGetSchema(operationId, statusCode, out var schema),
            $"apps/api/openapi.json publishes no {statusCode} JSON schema for operation '{operationId}'.");

        using var payload = JsonDocument.Parse(body);

        return ResponseContract.Violations(schema, payload.RootElement);
    }

    /// <summary>
    /// The rule-6 assertion for a status the document publishes no body for. Both halves
    /// are load-bearing: without the first, an endpoint that grew a documented 204 body
    /// passes; without the second, one that sent an undocumented body does.
    /// </summary>
    private static void AssertNoPublishedBody(string operationId, int statusCode, string body)
    {
        var document = JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument))!.AsObject();
        var contract = ResponseContract.FromDocument(document);

        Assert.False(
            contract.TryGetSchema(operationId, statusCode, out _),
            $"apps/api/openapi.json publishes a {statusCode} JSON schema for '{operationId}', "
            + "so this row belongs with the ones that assert a body.");

        Assert.Equal(string.Empty, body);
    }

    /// <summary>One onboarding operation, and what it takes to reach it.</summary>
    /// <param name="OperationId">Its operation id, and therefore its schema key.</param>
    /// <param name="Method">Its verb.</param>
    /// <param name="Path">Its path.</param>
    /// <param name="Body">Its request body, or null where it takes none.</param>
    /// <param name="Status">What it answers.</param>
    private sealed record OnboardingCase(
        string OperationId,
        string Method,
        string Path,
        string? Body,
        OnboardingCredential Credential,
        int Status);

    /// <summary>
    /// One auth operation, and what it takes to reach it — deconstructed into primitives
    /// before it reaches <c>TheoryData</c>, which takes only serializable arguments.
    /// </summary>
    /// <param name="OperationId">Its operation id, and therefore its schema key.</param>
    /// <param name="Method">Its verb.</param>
    /// <param name="Path">Its path.</param>
    /// <param name="Body">Its request body, or null where it takes none.</param>
    /// <param name="Credential">What the request has to present.</param>
    /// <param name="Status">What it answers.</param>
    private sealed record AuthCase(
        string OperationId,
        string Method,
        string Path,
        string? Body,
        AuthCredential Credential,
        int Status);
}
