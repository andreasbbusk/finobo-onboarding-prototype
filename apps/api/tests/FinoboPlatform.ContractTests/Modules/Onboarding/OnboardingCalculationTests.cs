using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.Api.HubSpot;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.Api.Modules.Onboarding.Requests;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.HubSpotUpload.Writes;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;
using static FinoboPlatform.ContractTests.Support.RefinancingCalculatorAnswers;
using static FinoboPlatform.ContractTests.Support.RefinancingCalculatorBodies;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

/// <summary>
/// <c>POST /onboarding/calculate</c> at the wire: the body it takes, what it answers, the proof it takes, what
/// it queues for HubSpot and the case it stores.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed partial class OnboardingCalculationTests
{
    private const string CalculatePath = OnboardingApiHost.CalculatePath;

    /// <summary>The provider's facts for <see cref="AddressSamples.Slug"/>.</summary>
    private static readonly PropertyFacts Facts = new()
    {
        PublicValuation = 2_890_000,
        PublicValuationYear = 2020,
        LastPurchaseDate = new DateOnly(2022, 6, 10),
        ConstructionYear = 1936,
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The types an unresolved address's candidates carry, and the one property type the warning logs.</summary>
    public static TheoryData<string[], string> UnresolvedCandidateTypes => new()
    {
        { ["housing_cooperative", "housing_cooperative"], "housing_cooperative" },
        { ["house", "plot"], "mixed" },
        { [], "unknown" },
    };

    // 4,000,000 less 2,450,000 of debt: a user_input is raised 13 % on the major-city list and 8 % off it; the rest
    // are taken as they come.
    public static TheoryData<int, string, decimal, decimal> ExampleOneValuations => new()
    {
        { 5000, "public_valuation", 1_550_000m, 0.6125m },
        { 5000, "avm", 1_550_000m, 0.6125m },
        { 4672, "last_sale", 1_550_000m, 0.6125m },
        { 5000, "user_input", 2_070_000m, 0.542m },
        { 4672, "user_input", 1_870_000m, 0.5671m },
    };

    [Theory]
    [MemberData(nameof(ExampleOneValuations))]
    public async Task Calculation_answers_example_1s_figures_and_raises_only_a_user_input_by_its_zone(
        int postcode,
        string valueSource,
        decimal freeEquity,
        decimal loanToValue)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(ExampleOneBody(postcode, valueSource)));
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(SpecExampleFigures.One with { FreeEquity = freeEquity, LoanToValue = loanToValue }, FiguresOf(body));
        Assert.Equal(SpecExample.OneLoanCounts, LoanCountsOf(body));
        Assert.True(body["persisted"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Calculation_stores_the_case_on_a_person_with_no_contact_and_answers_its_id()
    {
        var proof = OnboardingApiHost.LiveProof();
        await using var host = await OnboardingApiHost.StartAsync(proof);

        using var response = await SendAsync(host, Proved(RequestBody()));
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OnboardingApiHost.PersonId, body["caseId"]!.GetValue<Guid>());
        Assert.Equal(
            new UnclaimedPerson(new PersonContact(Email: null, Phone: null), ClaimExpiresAt: proof.ExpiresAt),
            Assert.Single(host.People.Created));
        // No goals were sent, and the goal write raises on an empty set.
        Assert.Equal([OnboardingWrite.Property, OnboardingWrite.Loans], host.OnboardingRepository.Calls);
        var run = Assert.Single(host.Calculator.Runs);
        Assert.Equal((OnboardingApiHost.PersonId, host.OnboardingRepository.Loans), (run.PersonId, run.Loans));
        Assert.NotNull(run.Calculation);
        Assert.Equal(1, host.Market.Calls);
    }

    // The body's property carries an estimate with no signal, which the stored valuation replaces.
    [Fact]
    public async Task Calculation_stores_the_property_valued_at_what_it_calculated_with()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(RequestBody(valueSource: $"\"{PropertyValueSources.UserInput}\"")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var property = host.OnboardingRepository.Property!;
        Assert.Equal((PropertyValue, ValueSource.UserInput), (property.EstimatedValue, ValueSources.Of(property)));
    }

    [Fact]
    public async Task Calculation_answers_its_case_with_persisted_false_when_the_run_was_not_stored()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Calculator.Persisted = false;

        using var response = await SendAsync(host, Proved(RequestBody()));
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(body["persisted"]!.GetValue<bool>());
        Assert.Equal(OnboardingApiHost.PersonId, body["caseId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task A_refused_case_write_answers_500_after_the_calculation_was_queued()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.OnboardingRepository.FailsAt = OnboardingWrite.Loans;

        using var response = await SendAsync(host, Proved(RequestBody()));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(("internal_error", OnboardingMessages.CaseWriteFailed), await ErrorAsync(response));
        Assert.Single(host.HubSpotUpload.Calculations);
        Assert.Empty(host.Calculator.Runs);
    }

    [Fact]
    public async Task Calculation_answers_403_without_a_proof()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, OnboardingApiHost.Anonymous(HttpMethod.Post, CalculatePath, RequestBody()));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(
            ("forbidden", AuthMessages.PhoneVerificationRequired),
            await ErrorAsync(response));
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Forbidden)]
    [InlineData(true, HttpStatusCode.BadRequest)]
    public async Task Calculation_answers_the_guard_before_the_body(bool proved, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var request = proved
            ? Proved(RequestBody(loanCategories: []))
            : OnboardingApiHost.Anonymous(HttpMethod.Post, CalculatePath, RequestBody(loanCategories: []));

        using var response = await SendAsync(host, request);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(LoanLimitCases.CategoryListsAndAcceptance), MemberType = typeof(LoanLimitCases))]
    public async Task Calculation_takes_each_loan_category_up_to_its_limit(string[] categories, bool accepted)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(RequestBody(categories)));

        Assert.Equal(accepted ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_loan_count_over_a_category_cap_is_a_bad_request_reported_under_loans()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(RequestBody([.. Enumerable.Repeat(LoanCategories.Mortgage, 4)])));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var error = payload.RootElement.GetProperty("error");

        Assert.Equal("bad_request", error.GetProperty("code").GetString());
        Assert.Single(error.GetProperty("details").GetProperty(nameof(CalculateRefinancingRequest.Loans)).EnumerateArray());
    }

    [Theory]
    [InlineData("loans")]
    [InlineData("consents")]
    public async Task A_null_list_item_is_a_bad_request(string list)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        body[list] = JsonNode.Parse("[null]");

        using var response = await SendAsync(host, Proved(body.ToJsonString()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", Core.Errors.BadRequestException.RequestValidationFailed), await ErrorAsync(response));
    }

    [Theory]
    [InlineData("0", HttpStatusCode.BadRequest)]
    [InlineData("-1", HttpStatusCode.BadRequest)]
    [InlineData("1e-28", HttpStatusCode.BadRequest)]
    [InlineData("0.5", HttpStatusCode.BadRequest)]
    [InlineData("1", HttpStatusCode.OK)]
    [InlineData("1.01", HttpStatusCode.OK)]
    [InlineData("1.001", HttpStatusCode.BadRequest)]
    [InlineData("9999999999", HttpStatusCode.OK)]
    [InlineData("9999999999.00000000000001", HttpStatusCode.BadRequest)]
    [InlineData("10000000000", HttpStatusCode.BadRequest)]
    public async Task The_request_bounds_the_property_value(string propertyValue, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(RequestBody(propertyValue: propertyValue)));

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("-0.01", HttpStatusCode.BadRequest)]
    [InlineData("-0", HttpStatusCode.OK)]
    [InlineData("-0.0", HttpStatusCode.OK)]
    [InlineData("0", HttpStatusCode.OK)]
    [InlineData("9999999999.00000000000001", HttpStatusCode.BadRequest)]
    public async Task The_request_bounds_a_loans_remaining_debt(string remainingDebt, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        body["loans"]![0]!["remainingDebt"] = JsonNode.Parse(remainingDebt);

        using var response = await SendAsync(host, Proved(body.ToJsonString()));

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("-0.01", HttpStatusCode.BadRequest)]
    [InlineData("-0", HttpStatusCode.OK)]
    [InlineData("0", HttpStatusCode.OK)]
    [InlineData("100", HttpStatusCode.OK)]
    [InlineData("4.375", HttpStatusCode.OK)]
    [InlineData("4.3751", HttpStatusCode.OK)]
    [InlineData("4.37510", HttpStatusCode.OK)]
    [InlineData("4.37501", HttpStatusCode.BadRequest)]
    [InlineData("100.01", HttpStatusCode.BadRequest)]
    [InlineData("100.00000000000001", HttpStatusCode.BadRequest)]
    [InlineData("100.0000000000000000000000001", HttpStatusCode.BadRequest)]
    public async Task The_request_bounds_a_loans_interest_rate(string interestRate, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        body["loans"]![0]!["interestRate"] = JsonNode.Parse(interestRate);

        using var response = await SendAsync(host, Proved(body.ToJsonString()));

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("0", HttpStatusCode.BadRequest)]
    [InlineData("999", HttpStatusCode.BadRequest)]
    [InlineData("1000", HttpStatusCode.OK)]
    [InlineData("9999", HttpStatusCode.OK)]
    [InlineData("10000", HttpStatusCode.BadRequest)]
    [InlineData("\"8000\"", HttpStatusCode.BadRequest)]
    [InlineData("null", HttpStatusCode.BadRequest)]
    public async Task Calculation_bounds_the_propertys_zip_code(string zipCode, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        body["property"]!["zipCode"] = JsonNode.Parse(zipCode);

        using var response = await SendAsync(host, Proved(body.ToJsonString()));

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("0")]
    [InlineData("9999")]
    public async Task Calculation_takes_a_size_from_0_to_9999_or_none(string squareMeters)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        body["property"]!["squareMeters"] = JsonNode.Parse(squareMeters);

        using var response = await SendAsync(host, Proved(body.ToJsonString()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("10000")]
    public async Task Calculation_answers_400_for_a_size_outside_0_to_9999(string squareMeters)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        body["property"]!["squareMeters"] = JsonNode.Parse(squareMeters);

        using var response = await SendAsync(host, Proved(body.ToJsonString()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", Core.Errors.BadRequestException.RequestValidationFailed), await ErrorAsync(response));
        Assert.Empty(host.HubSpotUpload.Calculations);
    }

    // 5000 is on the major-city list, so a user_input's free equity says which postcode the engine read.
    [Theory]
    [InlineData(null)]
    [InlineData(4672)]
    public async Task Calculation_calculates_and_queues_the_propertys_postcode_and_ignores_a_top_level_one(
        int? topLevelZipCode)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(ExampleOneBody(5000, "user_input"))!.AsObject();
        body.Remove("zipCode");
        if (topLevelZipCode is { } zipCode)
        {
            body["zipCode"] = zipCode;
        }

        using var response = await SendAsync(host, Proved(body.ToJsonString()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2_070_000, FiguresOf(await BodyAsync(response)).FreeEquity);
        Assert.Equal(5000, Assert.Single(host.HubSpotUpload.Calculations).Property.ZipCode);
    }

    [Theory]
    [InlineData("\"avm\"", HttpStatusCode.OK)]
    [InlineData("\"last_sale\"", HttpStatusCode.OK)]
    [InlineData("\"public_valuation\"", HttpStatusCode.OK)]
    [InlineData("\"user_input\"", HttpStatusCode.OK)]
    [InlineData("\"raadtilbolig\"", HttpStatusCode.BadRequest)]
    [InlineData("\"vur\"", HttpStatusCode.BadRequest)]
    [InlineData("\"AVM\"", HttpStatusCode.BadRequest)]
    [InlineData("\"\"", HttpStatusCode.BadRequest)]
    [InlineData("null", HttpStatusCode.BadRequest)]
    public async Task The_request_takes_only_a_known_value_source(string valueSource, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(RequestBody(valueSource: valueSource)));

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("valueSource")]
    [InlineData("email")]
    [InlineData("consents")]
    [InlineData("property")]
    [InlineData("household")]
    public async Task The_request_answers_400_when_a_required_field_is_missing(string field)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var complete = await SendAsync(host, Proved(RequestBody()));
        using var missing = await SendAsync(host, Proved(RequestBodyWithout(field)));

        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(missing)).Code);
        Assert.Single(host.HubSpotUpload.Calculations);
    }

    [Theory]
    [InlineData(0, HttpStatusCode.OK)]
    [InlineData(1, HttpStatusCode.BadRequest)]
    public async Task Calculation_bounds_the_propertys_enrichment_data(int overCap, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        // {"pad":"…"} costs ten characters around the padding.
        body["property"]!["enrichmentData"] = new JsonObject
        {
            ["pad"] = new string('x', EnrichedPropertyRules.EnrichmentDataMaxJsonLength - 10 + overCap),
        };

        using var response = await SendAsync(host, Proved(body.ToJsonString()));

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.OK, host.HubSpotUpload.Calculations.Count == 1);
    }

    [Fact]
    public async Task Calculation_queues_the_request_and_the_figures_it_answered_under_marketing_consent()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(RequestBody()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var calculation = Assert.Single(host.HubSpotUpload.Calculations);
        Assert.Equal(("ny.kunde@finobo.dk", PropertyValue), (calculation.Email, calculation.PropertyValue));
        Assert.Equal(("Njalsgade 21", Postcode, "København S"), (calculation.Property.Address, calculation.Property.ZipCode, calculation.Property.City));
        Assert.Equal(("Ejerlejlighed", 92), (calculation.Property.PropertyType, calculation.Property.SquareMeters));
        Assert.Equal((2, 1), (calculation.Adults, calculation.Children));
        Assert.Equal(FiguresOf(await BodyAsync(response)), calculation.Figures);
    }

    [Theory]
    [InlineData("note", LeadFieldLengths.LoanNote, HttpStatusCode.OK)]
    [InlineData("note", LeadFieldLengths.LoanNote + 1, HttpStatusCode.BadRequest)]
    [InlineData("otherVariableRateType", LeadFieldLengths.OtherVariableRateType, HttpStatusCode.OK)]
    [InlineData("otherVariableRateType", LeadFieldLengths.OtherVariableRateType + 1, HttpStatusCode.BadRequest)]
    public async Task Calculation_caps_a_loans_free_text(string field, int length, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var body = JsonNode.Parse(RequestBody())!;
        body["loans"]![0]![field] = new string('x', length);

        using var response = await SendAsync(host, Proved(body.ToJsonString()));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Calculation_stores_and_queues_the_goals_and_echoes_their_kinds_but_never_their_free_text()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, ProvedWithGoals("""[{"kind":"other","freeText":"Ny carport"},{"kind":"renovation"}]"""));
        var raw = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"goals\":[\"other\",\"renovation\"]", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("Ny carport", raw, StringComparison.Ordinal);
        OnboardingGoal[] goals = [new(GoalKind.Other, "Ny carport"), new(GoalKind.Renovation, null)];
        Assert.Equal(goals, host.OnboardingRepository.Goals);
        Assert.Equal(goals, Assert.Single(host.HubSpotUpload.Calculations).Goals);
    }

    [Fact]
    public async Task Calculation_answers_no_goal_kinds_when_the_goals_are_omitted()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(RequestBody()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await BodyAsync(response))["goals"]!.AsArray());
    }

    [Theory]
    [InlineData("""[{"kind":"other","freeText":"Ny carport"}]""", HttpStatusCode.OK)]
    [InlineData("""[{"kind":"other"}]""", HttpStatusCode.BadRequest)]
    [InlineData("""[{"kind":"other","freeText":" "}]""", HttpStatusCode.BadRequest)]
    [InlineData("""[{"kind":"move","freeText":"Til Aarhus"}]""", HttpStatusCode.BadRequest)]
    [InlineData("""[{"kind":"move"},{"kind":"move"}]""", HttpStatusCode.BadRequest)]
    [InlineData("""[{"kind":"monthly_savings"}]""", HttpStatusCode.BadRequest)]
    [InlineData("""[{"kind":42}]""", HttpStatusCode.BadRequest)]
    [InlineData("""[{"kind":"1"}]""", HttpStatusCode.BadRequest)]
    [InlineData("""[{"kind":"renovation, investing"}]""", HttpStatusCode.BadRequest)]
    public async Task Calculation_takes_free_text_on_other_only_and_each_kind_once(
        string goals,
        HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, ProvedWithGoals(goals));

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.OK, host.HubSpotUpload.Calculations.Count == 1);
    }

    [Theory]
    [InlineData(LeadFieldLengths.GoalFreeText, HttpStatusCode.OK)]
    [InlineData(LeadFieldLengths.GoalFreeText + 1, HttpStatusCode.BadRequest)]
    public async Task Calculation_caps_a_goals_free_text(int length, HttpStatusCode expected)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(
            host, ProvedWithGoals($$"""[{"kind":"other","freeText":"{{new string('x', length)}}"}]"""));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Calculation_queues_each_loan_with_what_it_costs_today_in_whole_kroner()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(ExampleOneBody(5000, "public_valuation")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var calculation = Assert.Single(host.HubSpotUpload.Calculations);
        Assert.Equal(
            [LoanCategories.Mortgage, LoanCategories.Mortgage, LoanCategories.BankLoan],
            calculation.Loans.Select(loan => loan.Category));
        Assert.Equal([10_523m, 1_400m, 2_968m], calculation.Loans.Select(loan => loan.MonthlyPayment));
    }

    [Fact]
    public async Task Calculation_queues_the_facts_cached_under_the_echoed_slug_and_logs_no_gap()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.EnrichmentCache.Cached = AddressSamples.Property with { Facts = Facts };

        using var response = await SendAsync(host, ProvedEchoingTheSlug());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Facts, Assert.Single(host.HubSpotUpload.Calculations).Property.Facts);
        Assert.Empty(host.AddressProvider.LookedUp);
        Assert.DoesNotContain(host.Logs.Records, log => log.Category == typeof(OnboardingEndpoints).FullName);
    }

    // 0, not null: the HubSpot upload sends a valuation only when it is positive.
    [Fact]
    public async Task Calculation_logs_a_cached_property_without_a_positive_public_valuation_with_its_type()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var facts = Facts with { PublicValuation = 0 };
        host.EnrichmentCache.Cached = AddressSamples.Property with
        {
            Facts = facts,
            EnrichmentData = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            {
                [EnrichedProperty.EnrichmentDataSlugKey] = JsonSerializer.SerializeToElement(AddressSamples.Slug),
                [EnrichedProperty.EnrichmentDataPropertyTypeKey] = JsonSerializer.SerializeToElement("plot"),
            },
        };

        using var response = await SendAsync(host, ProvedEchoingTheSlug());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(facts, Assert.Single(host.HubSpotUpload.Calculations).Property.Facts);
        Assert.Equal(("missing_valuation", "plot"), FactsWarning(host));
    }

    [Fact]
    public async Task Calculation_refetches_the_facts_on_a_cache_miss_and_stores_them()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.AddressProvider.Property = AddressProviderResults.Found(AddressSamples.Property with { Facts = Facts });

        using var response = await SendAsync(host, ProvedEchoingTheSlug());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Facts, Assert.Single(host.HubSpotUpload.Calculations).Property.Facts);
        Assert.Equal([AddressSamples.Slug], host.AddressProvider.LookedUp);
        Assert.Equal(Facts, Assert.Single(host.EnrichmentCache.Stored).Facts);
    }

    [Fact]
    public async Task Calculation_queues_the_facts_of_a_partial_answer_unstored_and_raises_no_issue()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.AddressProvider.Property = AddressProviderResults.Partial(
            AddressSamples.Property with { Facts = Facts, RegisteredLoans = [] });

        using var response = await SendAsync(host, ProvedEchoingTheSlug());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Facts, Assert.Single(host.HubSpotUpload.Calculations).Property.Facts);
        Assert.Empty(host.EnrichmentCache.Stored);
        Assert.Empty(host.Issues.Captured);
    }

    [Fact]
    public async Task Calculation_still_queues_the_write_and_its_facts_when_the_caller_aborts_mid_refetch()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.AddressProvider.Property = AddressProviderResults.Found(AddressSamples.Property with { Facts = Facts });
        host.AddressProvider.Stall = TimeSpan.FromMilliseconds(500);
        using var abort = new CancellationTokenSource();

        var responseTask = host.Client.SendAsync(ProvedEchoingTheSlug(), abort.Token);
        Assert.True(SpinWait.SpinUntil(() => host.AddressProvider.LookedUp.Count == 1, TimeSpan.FromSeconds(5)));
        await abort.CancelAsync();

        // The aborted send fails whatever the handler does, so only the queued write is evidence.
        await Record.ExceptionAsync(() => responseTask);
        Assert.True(SpinWait.SpinUntil(() => host.HubSpotUpload.Calculations.Count == 1, TimeSpan.FromSeconds(5)));
        Assert.Equal(Facts, host.HubSpotUpload.Calculations[0].Property.Facts);
    }

    [Fact]
    public async Task Calculation_queues_the_rest_without_facts_when_the_lookup_times_out()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.RaadtilboligOptions.TotalTimeout = TimeSpan.FromMilliseconds(50);
        host.AddressProvider.Stall = TimeSpan.FromSeconds(5);

        using var response = await SendAsync(host, ProvedEchoingTheSlug());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(Assert.Single(host.HubSpotUpload.Calculations).Property.Facts);
        Assert.Equal(("timeout", "unknown"), FactsWarning(host));
    }

    [Fact]
    public async Task Calculation_without_a_picked_address_queues_the_rest_without_a_lookup_and_logs_no_address()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(RequestBody()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(Assert.Single(host.HubSpotUpload.Calculations).Property.Facts);
        Assert.Empty(host.AddressProvider.LookedUp);
        Assert.Equal(("no_address", "unknown"), FactsWarning(host));
    }

    [Fact]
    public async Task Calculation_queues_the_rest_without_facts_or_a_lookup_and_logs_no_address_when_the_echoed_slug_is_refused()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, ProvedEchoingTheSlug("a/b"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(Assert.Single(host.HubSpotUpload.Calculations).Property.Facts);
        Assert.Empty(host.AddressProvider.LookedUp);
        Assert.Empty(host.Issues.Captured);
        Assert.Equal(("no_address", "unknown"), FactsWarning(host));
    }

    [Theory]
    [InlineData(false, "raadtilbolig_failed")]
    [InlineData(true, "not_in_raadtilbolig")]
    public async Task Calculation_queues_the_rest_without_facts_when_the_refetch_fails(bool missing, string reason)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.AddressProvider.Property = MissingOrFailed(missing);

        using var response = await SendAsync(host, ProvedEchoingTheSlug());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var calculation = Assert.Single(host.HubSpotUpload.Calculations);
        Assert.Null(calculation.Property.Facts);
        Assert.Equal(("Njalsgade 21", PropertyValue), (calculation.Property.Address, calculation.PropertyValue));
        var line = Assert.Single(host.Logs.Records, log => log.Category == typeof(OnboardingEndpoints).FullName);
        Assert.Equal((reason, "unknown"), (line.Fields["Reason"], line.Fields["PropertyType"]));
        Assert.DoesNotContain(AddressSamples.Slug, line.Message, StringComparison.Ordinal);
        Assert.Equal(missing ? 0 : 1, host.Issues.Captured.Count(issue => issue.Level == IssueLevel.Error));
    }

    // No address in the slug, so enrich throws where it would answer with the pick.
    [Theory]
    [InlineData(false, "raadtilbolig_failed")]
    [InlineData(true, "not_in_raadtilbolig")]
    public async Task Calculation_logs_the_lookups_own_cause_when_the_echoed_slug_reads_as_no_address(bool missing, string reason)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.AddressProvider.Property = MissingOrFailed(missing);

        using var response = await SendAsync(host, ProvedEchoingTheSlug("missing-property"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(Assert.Single(host.HubSpotUpload.Calculations).Property.Facts);
        Assert.Equal((reason, "unknown"), FactsWarning(host));
    }

    [Theory]
    [MemberData(nameof(UnresolvedCandidateTypes))]
    public async Task Calculation_logs_an_unresolved_address_with_the_one_type_its_candidates_share(string[] candidateTypes, string propertyType)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.AddressProvider.Property = AddressProviderResults.Missing<EnrichedProperty>(
            new AddressProviderMiss(IsUnresolved: true) { CandidateTypes = candidateTypes });

        using var response = await SendAsync(host, ProvedEchoingTheSlug());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(Assert.Single(host.HubSpotUpload.Calculations).Property.Facts);
        Assert.Equal(("unresolved", propertyType), FactsWarning(host));
    }

    [Theory]
    [InlineData("""[{"consentType":"marketing_information","granted":false}]""")]
    [InlineData("""[{"consentType":"one_to_one","granted":true}]""")]
    public async Task Calculation_without_marketing_consent_queues_nothing_and_answers_the_same_figures(
        string consents)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        var bodyWithoutConsent = JsonNode.Parse(RequestBody())!;
        bodyWithoutConsent["consents"] = JsonNode.Parse(consents);

        using var consentedResponse = await SendAsync(host, Proved(RequestBody()));
        using var unconsentedResponse = await SendAsync(host, Proved(bodyWithoutConsent.ToJsonString()));

        Assert.Equal(HttpStatusCode.OK, unconsentedResponse.StatusCode);
        Assert.Equal(FiguresOf(await BodyAsync(consentedResponse)), FiguresOf(await BodyAsync(unconsentedResponse)));
        Assert.Single(host.HubSpotUpload.Calculations);
        var line = Assert.Single(host.Logs.Records, log => log.Category == typeof(MarketingConsentGate).FullName);
        Assert.DoesNotContain("ny.kunde@finobo.dk", line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["{OriginalFormat}"], line.Fields.Keys);
    }

    // ASP.NET Core refuses any endpoint whose authorization metadata no middleware evaluated.
    [Fact]
    public async Task Calculation_is_not_served_without_the_authorization_middleware()
    {
        await using var host = await OnboardingApiHost.StartAsync(OnboardingApiHost.LiveProof(), guarded: false);

        using var response = await SendAsync(host, OnboardingApiHost.Anonymous(HttpMethod.Post, CalculatePath, RequestBody()));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(host.HubSpotUpload.Calculations);
    }

    /// <summary>The provider's miss, with no candidates, or else a failure that is ours to fix.</summary>
    private static AddressProviderResult<EnrichedProperty> MissingOrFailed(bool missing) =>
        missing
            ? AddressProviderResults.Missing<EnrichedProperty>(AddressProviderMiss.NoKnownProperty)
            : AddressProviderResults.Failed<EnrichedProperty>(new AddressProviderFailure(AddressProviderFailureKind.UnexpectedShape));

    /// <summary>The reason and property type of the one property-facts warning the calculation logged.</summary>
    private static (object? Reason, object? PropertyType) FactsWarning(OnboardingApiHost host)
    {
        var line = Assert.Single(host.Logs.Records, log => log.Category == typeof(OnboardingEndpoints).FullName);

        return (line.Fields["Reason"], line.Fields["PropertyType"]);
    }

    /// <summary>The request, its property echoing a slug, by default <see cref="AddressSamples.Slug"/> as the enrich response gave it.</summary>
    private static HttpRequestMessage ProvedEchoingTheSlug(string slug = AddressSamples.Slug)
    {
        var body = JsonNode.Parse(RequestBody())!;
        body["property"]!["enrichmentData"] = new JsonObject { [EnrichedProperty.EnrichmentDataSlugKey] = slug };

        return Proved(body.ToJsonString());
    }

    /// <summary>The request carrying <paramref name="goals"/>, raw JSON.</summary>
    private static HttpRequestMessage ProvedWithGoals(string goals)
    {
        var body = JsonNode.Parse(RequestBody())!;
        body["goals"] = JsonNode.Parse(goals);

        return Proved(body.ToJsonString());
    }

    /// <summary>The request carrying the phone-verified proof cookie.</summary>
    private static HttpRequestMessage Proved(string body) => OnboardingApiHost.Proved(HttpMethod.Post, CalculatePath, body);

    /// <summary>The contact properties the one queued calculation writes to HubSpot.</summary>
    private static IReadOnlyDictionary<string, string> QueuedProperties(OnboardingApiHost host) =>
        CalculationWrite.From(Assert.Single(host.HubSpotUpload.Calculations)).Properties;

    /// <summary>
    /// Sends the request and disposes it only afterwards: disposed earlier, its content goes with it
    /// and a request with a body arrives without one.
    /// </summary>
    private static async Task<HttpResponseMessage> SendAsync(OnboardingApiHost host, HttpRequestMessage request)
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
