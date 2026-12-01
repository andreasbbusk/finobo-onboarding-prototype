using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;
using static FinoboPlatform.ContractTests.Support.RefinancingCalculatorAnswers;
using static FinoboPlatform.ContractTests.Support.RefinancingCalculatorBodies;

namespace FinoboPlatform.ContractTests.Modules.Calculators;

/// <summary>
/// The signed-in calculator at the wire: the body it takes, what it answers, the credential it takes and what it
/// hands an <see cref="ICalculatorRunner"/>.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class CalculatorEndpointTests
{
    private const string RefinancingCalculatorPath = CalculatorsApiHost.RefinancingCalculatorPath;

    // Each row sends a field another kind takes, so the refusal is the kind's own.
    private static readonly Dictionary<string, (string Field, string Value)> FieldsEachKindDoesNotTake = new()
    {
        [LoanCategories.Mortgage] = ("monthlyPayment", "2000"),
        [LoanCategories.BankLoan] = ("variableSubtype", "\"F5\""),
        [LoanCategories.CarLoan] = ("remainingTermYears", "5"),
        [LoanCategories.ConsumerLoan] = ("repayment", "\"afdrag\""),
        [LoanCategories.StudentLoan] = ("note", "\"SU-lån\""),
        [LoanCategories.FamilyLoan] = ("refinancingDate", "\"2027-01-01\""),
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // Every kind the wire takes, so a kind that is not strict, or has no row above, fails here.
    public static TheoryData<string, string, string> KindsWithAFieldTheyDoNotTake =>
    [
        .. WireLoanKinds.Categories.Select(category =>
            (category, FieldsEachKindDoesNotTake[category].Field, FieldsEachKindDoesNotTake[category].Value)),
    ];

    [Fact]
    public async Task Refinancing_calculator_answers_200_with_the_runs_figures_and_persisted_true()
    {
        await using var host = await CalculatorsApiHost.StartAsync();

        using var response = await SendAsync(host, SignedIn());
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body["persisted"]!.GetValue<bool>());
        Assert.Equal(SpecExampleFigures.One, FiguresOf(body));
        Assert.Equal(SpecExample.OneLoanCounts, LoanCountsOf(body));
    }

    [Fact]
    public async Task Refinancing_calculator_hands_the_caller_and_the_case_they_sent_to_the_run()
    {
        await using var host = await CalculatorsApiHost.StartAsync();

        using var response = await SendAsync(host, SignedIn());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var run = Assert.Single(host.Calculator.Runs);
        var expected = SpecExample.One.Request();
        Assert.Equal(CalculatorsApiHost.AuthUserId, run.AuthUserId);
        Assert.Equal(expected.Property, run.Request?.Property);
        Assert.Equal(expected.Loans, run.Request?.Loans);
    }

    [Fact]
    public async Task Refinancing_calculator_answers_200_with_persisted_false_when_the_run_was_not_stored()
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        host.Calculator.Persisted = false;

        using var response = await SendAsync(host, SignedIn());
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(body["persisted"]!.GetValue<bool>());
        Assert.Equal(6_723, body["monthlySavings"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Refinancing_calculator_answers_404_for_a_caller_with_no_person_row()
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        host.Calculator.Failure = new Core.Errors.NotFoundException(AuthMessages.PersonNotFound);

        using var response = await SendAsync(host, SignedIn());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(("not_found", AuthMessages.PersonNotFound), await ErrorAsync(response));
    }

    [Fact]
    public async Task Refinancing_calculator_answers_500_without_repeating_what_the_database_said()
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        host.Calculator.Failure = new Core.Errors.InternalErrorException(
            AuthMessages.PersonLookupFailed,
            new InvalidOperationException("Failing row contains (secret-financial-figures)"));

        using var response = await SendAsync(host, SignedIn());
        var raw = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(("internal_error", AuthMessages.PersonLookupFailed), await ErrorAsync(response));
        Assert.DoesNotContain("secret-financial-figures", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refinancing_calculator_answers_401_without_a_session()
    {
        await using var host = await CalculatorsApiHost.StartAsync();

        using var response = await SendAsync(
            host, CalculatorsApiHost.Anonymous(HttpMethod.Post, RefinancingCalculatorPath, RequestBody()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Calculator.Runs);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.BadRequest)]
    public async Task Refinancing_calculator_answers_the_guard_before_the_body(bool signedIn, HttpStatusCode expected)
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        var request = signedIn
            ? CalculatorsApiHost.Authenticated(HttpMethod.Post, RefinancingCalculatorPath, RequestBody(loanCategories: []))
            : CalculatorsApiHost.Anonymous(HttpMethod.Post, RefinancingCalculatorPath, RequestBody(loanCategories: []));

        using var response = await SendAsync(host, request);

        Assert.Equal(expected, response.StatusCode);
        Assert.Empty(host.Calculator.Runs);
    }

    [Theory]
    [InlineData(RefinancingCalculatorPath, "RefinancingCalculatorRequest")]
    [InlineData(OnboardingApiHost.CalculatePath, "CalculateRefinancingRequest")]
    public void Each_route_publishes_its_refinancing_calculator_request_as_its_required_body(string path, string schema)
    {
        var requestBody = PublishedOperation(path)["requestBody"]!;

        Assert.True(requestBody["required"]!.GetValue<bool>());
        Assert.Equal(
            $"#/components/schemas/{schema}",
            requestBody["content"]!["application/json"]!["schema"]!["$ref"]!.GetValue<string>());
    }

    [Theory]
    [MemberData(nameof(LoanLimitCases.CategoryListsAndAcceptance), MemberType = typeof(LoanLimitCases))]
    public async Task Refinancing_calculator_takes_each_loan_category_up_to_its_limit(string[] categories, bool accepted)
    {
        await using var host = await CalculatorsApiHost.StartAsync();

        using var response = await SendAsync(
            host, CalculatorsApiHost.Authenticated(HttpMethod.Post, RefinancingCalculatorPath, RequestBody(categories)));

        Assert.Equal(accepted ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_null_loan_is_a_bad_request()
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        body["loans"] = JsonNode.Parse("[null]");

        using var response = await SendAsync(
            host, CalculatorsApiHost.Authenticated(HttpMethod.Post, RefinancingCalculatorPath, body.ToJsonString()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", Core.Errors.BadRequestException.RequestValidationFailed), await ErrorAsync(response));
    }

    [Fact]
    public async Task A_loan_may_send_its_category_last()
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        var loan = LoanOf(LoanCategories.Mortgage);
        loan.Remove("category");
        loan["category"] = LoanCategories.Mortgage;

        using var response = await SendLoanAsync(host, loan);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(LoanCategories.Mortgage, Assert.Single(host.Calculator.Runs).Request?.Loans[0].Category);
    }

    [Fact]
    public async Task A_loan_without_a_category_is_a_bad_request()
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        var loan = LoanOf(LoanCategories.Mortgage);
        loan.Remove("category");

        using var response = await SendLoanAsync(host, loan);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", Core.Errors.BadRequestException.RequestValidationFailed), await ErrorAsync(response));
    }

    [Fact]
    public async Task A_loan_of_an_unknown_category_is_a_bad_request()
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        var loan = LoanOf(LoanCategories.CarLoan);
        loan["category"] = "other";

        using var response = await SendLoanAsync(host, loan);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", Core.Errors.BadRequestException.RequestValidationFailed), await ErrorAsync(response));
    }

    [Theory]
    [MemberData(nameof(KindsWithAFieldTheyDoNotTake))]
    public async Task A_loan_with_a_field_its_kind_does_not_take_is_a_bad_request(string category, string field, string value)
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        var loan = LoanOf(category);
        loan[field] = JsonNode.Parse(value);

        using var response = await SendLoanAsync(host, loan);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", Core.Errors.BadRequestException.RequestValidationFailed), await ErrorAsync(response));
    }

    [Theory]
    [InlineData("rateType")]
    [InlineData("repayment")]
    public async Task A_home_loan_without_its_rate_type_or_repayment_is_a_bad_request(string field)
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        var loan = LoanOf(LoanCategories.BankLoan);
        loan.Remove(field);

        using var response = await SendLoanAsync(host, loan);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", Core.Errors.BadRequestException.RequestValidationFailed), await ErrorAsync(response));
    }

    [Theory]
    [InlineData("0", HttpStatusCode.BadRequest)]
    [InlineData("999", HttpStatusCode.BadRequest)]
    [InlineData("1000", HttpStatusCode.OK)]
    [InlineData("9999", HttpStatusCode.OK)]
    [InlineData("10000", HttpStatusCode.BadRequest)]
    [InlineData("\"8000\"", HttpStatusCode.BadRequest)]
    [InlineData("null", HttpStatusCode.BadRequest)]
    public async Task Refinancing_calculator_bounds_the_zip_code_it_calculates_with(string zipCode, HttpStatusCode expected)
    {
        await using var host = await CalculatorsApiHost.StartAsync();

        using var response = await SendAsync(
            host, CalculatorsApiHost.Authenticated(HttpMethod.Post, RefinancingCalculatorPath, RequestBody(zipCode: zipCode)));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Refinancing_calculator_answers_400_without_a_zip_code()
    {
        await using var host = await CalculatorsApiHost.StartAsync();

        using var response = await SendAsync(
            host, CalculatorsApiHost.Authenticated(HttpMethod.Post, RefinancingCalculatorPath, RequestBodyWithout("zipCode")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Calculator.Runs);
    }

    [Fact]
    public async Task Refinancing_calculator_answers_400_for_an_interest_rate_a_hair_above_100()
    {
        await using var host = await CalculatorsApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        body["loans"]![0]!["interestRate"] = JsonNode.Parse("100.00000000000001");

        using var response = await SendAsync(
            host, CalculatorsApiHost.Authenticated(HttpMethod.Post, RefinancingCalculatorPath, body.ToJsonString()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Calculator.Runs);
    }

    [Fact]
    public async Task Refinancing_calculator_answers_400_for_a_property_value_below_1()
    {
        await using var host = await CalculatorsApiHost.StartAsync();

        using var response = await SendAsync(
            host, CalculatorsApiHost.Authenticated(HttpMethod.Post, RefinancingCalculatorPath, RequestBody(propertyValue: "1e-28")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Calculator.Runs);
    }

    [Fact]
    public void The_request_publishes_the_zip_code_and_value_source_as_required()
    {
        Assert.Equal(["propertyValue", "valueSource", "zipCode", "loans"], PublishedRequired("RefinancingCalculatorRequest"));
        Assert.Equal(
            ValueSources.All.Select(source => source.WireValue()),
            PublishedProperty("RefinancingCalculatorRequest", "valueSource")["enum"]!.AsArray()
                .Select(value => value!.GetValue<string>()));
    }

    // [AllowedValues] alone still refuses an absent value, so only the published list shows the field is required.
    [Theory]
    [InlineData("LoanInputMortgage")]
    [InlineData("LoanInputBankLoan")]
    public void Each_home_loan_publishes_its_rate_type_and_repayment_as_required(string component)
    {
        var required = PublishedRequired(component);

        Assert.Contains("rateType", required);
        Assert.Contains("repayment", required);
    }

    [Theory]
    [InlineData("LoanInputCarLoan")]
    [InlineData("LoanInputConsumerLoan")]
    [InlineData("LoanInputStudentLoan")]
    [InlineData("LoanInputFamilyLoan")]
    public void Each_other_loan_publishes_its_monthly_payment_as_required_and_takes_no_term(string component)
    {
        Assert.Equal(["remainingDebt", "interestRate", "monthlyPayment"], PublishedRequired(component));
        Assert.Null(PublishedComponent(component)["properties"]!["remainingTermYears"]);
    }

    [Theory]
    [InlineData("CalculateRefinancingResponse")]
    [InlineData("RefinancingCalculatorResponse")]
    public void Both_calculator_responses_publish_persisted_as_a_boolean(string component)
    {
        var persisted = PublishedProperty(component, "persisted");

        Assert.Equal("boolean", persisted["type"]?.GetValue<string>());
        Assert.Null(persisted["enum"]);
    }

    [Theory]
    [InlineData("CalculateRefinancingResponse", "uuid")]
    [InlineData("RefinancingCalculatorResponse", null)]
    public void Only_the_calculation_publishes_its_case_id_as_a_required_uuid(string component, string? format)
    {
        Assert.Equal(format, PublishedComponent(component)["properties"]!["caseId"]?["format"]?.GetValue<string>());
        Assert.Equal(format is not null, PublishedRequired(component).Contains("caseId"));
    }

    // The counts are not stored, so the onboarding result, which recalls a stored run, has none.
    [Theory]
    [InlineData("RefinancingCalculatorResponse", "integer")]
    [InlineData("CalculateRefinancingResponse", "integer")]
    [InlineData("CalculatorResult", null)]
    public void Only_the_calculator_responses_publish_the_loan_counts_as_required_integers(string component, string? type)
    {
        string[] countProperties = ["currentLoanCount", "newLoanCount"];
        var properties = PublishedComponent(component)["properties"]!.AsObject();

        Assert.All(countProperties, property => Assert.Equal(type, properties[property]?["type"]?.GetValue<string>()));
        Assert.All(countProperties, property => Assert.Equal(type is not null, PublishedRequired(component).Contains(property)));
    }

    // ASP.NET Core refuses any endpoint whose authorization metadata no middleware evaluated.
    [Fact]
    public async Task Refinancing_calculator_is_not_served_without_the_authorization_middleware()
    {
        await using var host = await CalculatorsApiHost.StartAsync(guarded: false);

        using var response = await SendAsync(
            host, CalculatorsApiHost.Anonymous(HttpMethod.Post, RefinancingCalculatorPath, RequestBody()));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(host.Calculator.Runs);
    }

    /// <summary>The signed-in request for the spec's example 1, on the major-city list.</summary>
    private static HttpRequestMessage SignedIn() =>
        CalculatorsApiHost.Authenticated(HttpMethod.Post, RefinancingCalculatorPath, ExampleOneBody(5000, "public_valuation"));

    /// <summary>
    /// The wire names a component publishes as required: dropping a C# <c>required</c> changes no
    /// status on this route, only this list, and makes the generated Zod member <c>.optional()</c>.
    /// </summary>
    private static IReadOnlyList<string> PublishedRequired(string component) =>
        [.. PublishedComponent(component)["required"]!.AsArray().Select(name => name!.GetValue<string>())];

    private static JsonObject PublishedProperty(string component, string wireName) =>
        PublishedComponent(component)["properties"]![wireName]!.AsObject();

    private static JsonObject PublishedComponent(string component) => PublishedSchemas()[component]!.AsObject();

    private static JsonObject PublishedSchemas() => PublishedDocument()["components"]!["schemas"]!.AsObject();

    private static JsonObject PublishedOperation(string path) => PublishedDocument()["paths"]![path]!["post"]!.AsObject();

    private static JsonObject PublishedDocument() =>
        JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument))!.AsObject();

    /// <summary>Sends the signed-in request with <paramref name="loan"/> as its only loan.</summary>
    private static Task<HttpResponseMessage> SendLoanAsync(CalculatorsApiHost host, JsonObject loan)
    {
        var body = JsonNode.Parse(RequestBody())!;
        body["loans"] = new JsonArray(loan);

        return SendAsync(host, CalculatorsApiHost.Authenticated(HttpMethod.Post, RefinancingCalculatorPath, body.ToJsonString()));
    }

    /// <summary>
    /// Sends the request and disposes it only afterwards: disposed earlier, its content goes with it
    /// and a request with a body arrives without one.
    /// </summary>
    private static async Task<HttpResponseMessage> SendAsync(CalculatorsApiHost host, HttpRequestMessage request)
    {
        using (request)
        {
            return await host.Client.SendAsync(request, Cancellation);
        }
    }

    private static async Task<JsonObject> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!.AsObject();

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        return (error.GetProperty("code").GetString() ?? string.Empty,
                error.GetProperty("message").GetString() ?? string.Empty);
    }
}
