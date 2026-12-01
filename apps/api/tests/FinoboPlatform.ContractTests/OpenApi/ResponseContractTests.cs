using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    /// configured; an endpoint needing a credential or a store goes in a list of its own.
    /// <c>OpenApiDocumentTests</c> compares these lists
    /// against the document as sets, so a forgotten row fails rather than shipping an
    /// endpoint with no rule-6 coverage.
    /// </summary>
    private static readonly (string OperationId, string Method, string Path, string? Body, int Status)[] Endpoints =
    [
        ("getHealth", "GET", "/health", null, 200),
        ("submitLead", "POST", "/onboarding/lead", LeadBody, 204),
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
    /// The same, for the onboarding operations, on
    /// <see cref="OnboardingApiHost"/>. One answers 204 and publishes no body, so its
    /// row asserts the mirror-image question instead.
    /// </summary>
    private static readonly OnboardingCase[] OnboardingEndpoints =
    [
        new("calculateRefinancing", "POST", "/onboarding/calculate", RefinancingCalculatorBodies.Valid, OnboardingCredential.PhoneVerifiedProof, 200),
        new("acceptEconomicCheck", "POST", "/onboarding/economic-check", EconomicCheckBody, OnboardingCredential.PhoneVerifiedProof, 204),
        new("listBanks", "GET", "/onboarding/banks", null, OnboardingCredential.None, 200),
        new("estimateFixedExpenses", "POST", "/onboarding/fixed-expenses-estimate", """{"household":{"adults":2,"children":2},"income":{"firstAdultGrossMonthlySalary":50000,"secondAdultGrossMonthlySalary":26000}}""", OnboardingCredential.None, 200),
    ];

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

    /// <summary>The operation ids the covered case lists cover.</summary>
    internal static IReadOnlyList<string> CoveredOperationIds =>
    [
        .. Endpoints.Select(endpoint => endpoint.OperationId),
        .. OtpEndpoints.Select(endpoint => endpoint.OperationId),
        .. AddressEndpoints.Select(endpoint => endpoint.OperationId),
        .. OnboardingEndpoints.Select(endpoint => endpoint.OperationId),
        "getMeetingSlots",
        "bookMeeting",
    ];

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
}
