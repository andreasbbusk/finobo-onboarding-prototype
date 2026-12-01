using System.Net;
using System.Text.Json;
using FinoboPlatform.Api.Modules.Address;
using FinoboPlatform.ContractTests.Http;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Address;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Address;

/// <summary>
/// The two address endpoints through the real pipeline, unguarded because onboarding has no
/// session yet; the per-IP limit in <see cref="RateLimitingTests"/> stands in for a credential.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class AddressEndpointTests
{
    private const string SearchPath = "/address/search";

    private const string EnrichPath = "/address/enrich";

    private const string EnrichBody = $$"""{"slug":"{{AddressSamples.Slug}}"}""";

    private const string EnrichBodyWithLabel =
        $$"""{"slug":"{{AddressSamples.Slug}}","displayLabel":"Njalsgade 21, 2300 København S"}""";

    private static readonly StoredBanks SubmittingBankListed =
        new([new BankOption("Sparekassen Danmark", AddressSamples.MortgageSubmitterCvr)], DateTimeOffset.UnixEpoch);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Search_answers_200_with_the_matches_the_provider_found()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await SearchAsync(host, "njalsgade 21");
        var suggestion = (await ReadAsync(response)).GetProperty("suggestions").EnumerateArray().Single();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AddressSamples.Slug, suggestion.GetProperty("id").GetString());
        Assert.Equal("Njalsgade 21, 2300 København S", suggestion.GetProperty("displayLabel").GetString());
        Assert.Equal("Njalsgade 21", suggestion.GetProperty("address").GetString());
        Assert.Equal(2300, suggestion.GetProperty("zipCode").GetInt32());
        Assert.Equal("København S", suggestion.GetProperty("city").GetString());
        Assert.Equal("njalsgade 21", Assert.Single(host.Provider.Searched));
    }

    [Fact]
    public async Task Search_answers_200_with_an_empty_list_when_nothing_matched()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Provider.Suggestions = AddressProviderResults.Found<IReadOnlyList<AddressSuggestion>>([]);

        using var response = await SearchAsync(host, "xyzw");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await ReadAsync(response)).GetProperty("suggestions").EnumerateArray());
    }

    [Fact]
    public async Task Search_puts_Danish_characters_on_the_wire_unescaped()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Provider.Suggestions = AddressProviderResults.Found<IReadOnlyList<AddressSuggestion>>(
            [new AddressSuggestion("udbyhojvej-10-8930-randers-no", "Udbyhøjvej 10, 8930 Randers NØ")
            {
                Address = "Udbyhøjvej 10",
                ZipCode = 8930,
                City = "Randers NØ",
            }]);

        using var response = await SearchAsync(host, "Udbyhøjvej");
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Contains("Udbyhøjvej 10", body, StringComparison.Ordinal);
        Assert.Contains("Randers NØ", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_answers_502_when_the_provider_did_not_answer()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Provider.Suggestions = AddressProviderResults.Failed<IReadOnlyList<AddressSuggestion>>(
            new AddressProviderFailure(AddressProviderFailureKind.UnexpectedShape)
            {
                Issues = ["0.address.slug:invalid_type"],
            });

        using var response = await SearchAsync(host, "njalsgade 21");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(("bad_gateway", "Address search failed"), await ErrorAsync(response));
    }

    [Fact]
    public async Task Search_calls_the_provider_at_the_four_character_floor()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await SearchAsync(host, "njal");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("njal", Assert.Single(host.Provider.Searched));
    }

    [Theory]
    [InlineData("nja", "three characters, one short of the floor")]
    [InlineData("n", "one character")]
    [InlineData("", "an empty query")]
    public async Task Search_answers_400_for(string query, string reason)
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await SearchAsync(host, query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Provider.Searched);
        Assert.NotEmpty(reason);
    }

    [Fact]
    public async Task Search_answers_400_when_the_query_parameter_is_absent()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await host.Client.GetAsync(new Uri(SearchPath, UriKind.Relative), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Provider.Searched);
    }

    [Fact]
    public async Task Search_answers_400_with_its_own_message_for_a_query_outside_what_an_address_holds()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await SearchAsync(host, "njalsgade 21/1");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", AddressMessages.QueryNotSearchable), await ErrorAsync(response));
        Assert.Empty(host.Provider.Searched);
    }

    [Fact]
    public async Task Enrich_answers_200_with_the_mapped_property_and_its_provenance()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(host, EnrichBody);
        var property = (await ReadAsync(response)).GetProperty("property");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Njalsgade 21", property.GetProperty("address").GetString());
        Assert.Equal(2300, property.GetProperty("zipCode").GetInt32());
        Assert.Equal("København S", property.GetProperty("city").GetString());
        Assert.Equal("Ejerlejlighed", property.GetProperty("propertyType").GetString());
        Assert.Equal(92, property.GetProperty("squareMeters").GetInt32());
        Assert.Equal(3_850_000, property.GetProperty("estimatedValue").GetDecimal());
        Assert.Equal("avm", property.GetProperty("estimatedValueSignal").GetString());
        Assert.Equal("100012345", property.GetProperty("bbrNumber").GetString());
        Assert.Equal(
            "avm",
            property.GetProperty("enrichmentData").GetProperty("signal").GetString());
    }

    [Fact]
    public async Task Enrich_answers_the_registered_loans_beside_the_property_rather_than_in_it()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(host, EnrichBody);
        var body = await ReadAsync(response);
        var loans = body.GetProperty("registeredLoans").EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, loans.Count);
        Assert.Equal(LoanCategories.Mortgage, loans[0].GetProperty("category").GetString());
        Assert.Equal(2_400_000, loans[0].GetProperty("remainingDebt").GetDecimal());
        Assert.Equal(4.38m, loans[0].GetProperty("interestRate").GetDecimal());
        Assert.Equal(26, loans[0].GetProperty("remainingTermYears").GetInt32());
        Assert.Equal(LoanCategories.BankLoan, loans[1].GetProperty("category").GetString());
        Assert.Equal(JsonValueKind.Null, loans[1].GetProperty("interestRate").ValueKind);
        Assert.Equal(JsonValueKind.Null, loans[1].GetProperty("remainingTermYears").ValueKind);
        Assert.False(body.GetProperty("property").TryGetProperty("registeredLoans", out _));
    }

    [Fact]
    public async Task Enrich_omits_an_unknown_rate_type_and_subtype_and_sends_an_unknown_date_and_lender_as_null()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(host, EnrichBody);
        var loans = (await ReadAsync(response)).GetProperty("registeredLoans").EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(LoanRateTypes.Variable, loans[0].GetProperty("rateType").GetString());
        Assert.Equal(LoanVariableSubtypes.FKort, loans[0].GetProperty("variableSubtype").GetString());
        Assert.Equal("2028-01-01", loans[0].GetProperty("refinancingDate").GetString());
        Assert.Equal("Eksempel Realkredit", loans[0].GetProperty("lender").GetString());
        Assert.False(loans[1].TryGetProperty("rateType", out _));
        Assert.False(loans[1].TryGetProperty("variableSubtype", out _));
        Assert.Equal(JsonValueKind.Null, loans[1].GetProperty("refinancingDate").ValueKind);
        Assert.Equal(JsonValueKind.Null, loans[1].GetProperty("lender").ValueKind);
    }

    [Fact]
    public async Task Enrich_keeps_the_lender_and_submitter_CVR_out_of_the_registered_loans()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(host, EnrichBody);
        var loans = (await ReadAsync(response)).GetProperty("registeredLoans").EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEmpty(loans);
        Assert.All(loans, loan => Assert.False(loan.TryGetProperty("lenderCvr", out _)));
        Assert.All(loans, loan => Assert.False(loan.TryGetProperty("registrationSubmitterCvr", out _)));
    }

    [Fact]
    public async Task Enrich_omits_the_value_source_rather_than_sending_null()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(host, EnrichBody);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.DoesNotContain("estimatedValueSource", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Enrich_omits_the_signal_rather_than_sending_null_where_there_is_no_estimate()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Cache.Cached = AddressSamples.Property with { EstimatedValue = null, EstimatedValueSignal = null };

        using var response = await EnrichAsync(host, EnrichBody);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"estimatedValue\":null", body, StringComparison.Ordinal);
        Assert.DoesNotContain("estimatedValueSignal", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Enrich_answers_a_cached_property_without_calling_the_provider()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Cache.Cached = AddressSamples.Property with { Address = "Cached Street 1" };

        using var response = await EnrichAsync(host, EnrichBody);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "Cached Street 1",
            (await ReadAsync(response)).GetProperty("property").GetProperty("address").GetString());
        Assert.Empty(host.Provider.LookedUp);
        Assert.Empty(host.Cache.Stored);
    }

    [Fact]
    public async Task Enrich_stores_what_it_fetched()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(host, EnrichBody);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AddressSamples.Slug, Assert.Single(host.Provider.LookedUp));
        Assert.Equal("Njalsgade 21", Assert.Single(host.Cache.Stored).Address);
    }

    [Fact]
    public async Task Enrich_answers_404_when_the_provider_has_no_such_property_and_the_slug_is_no_address()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Provider.Property = AddressProviderResults.Missing<EnrichedProperty>(AddressProviderMiss.NoKnownProperty);

        using var response = await EnrichAsync(host, """{"slug":"missing-property"}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(("not_found", "Property not found"), await ErrorAsync(response));
        Assert.Empty(host.Cache.Stored);
    }

    [Fact]
    public async Task Enrich_answers_200_with_the_picked_address_alone_when_the_provider_has_no_such_property()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Provider.Property = AddressProviderResults.Missing<EnrichedProperty>(AddressProviderMiss.NoKnownProperty);

        using var response = await EnrichAsync(host, EnrichBodyWithLabel);
        var body = await ReadAsync(response);
        var property = body.GetProperty("property");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Njalsgade 21", property.GetProperty("address").GetString());
        Assert.Equal("København S", property.GetProperty("city").GetString());
        Assert.All(
            ["propertyType", "squareMeters", "estimatedValue"],
            field => Assert.Equal(JsonValueKind.Null, property.GetProperty(field).ValueKind));
        Assert.Equal(0, body.GetProperty("registeredLoans").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("suggestedBank").ValueKind);
        Assert.Empty(host.Cache.Stored);
    }

    [Fact]
    public async Task Enrich_answers_200_with_the_picked_address_alone_when_the_provider_did_not_answer()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Provider.Property = AddressProviderResults.Failed<EnrichedProperty>(
            new AddressProviderFailure(AddressProviderFailureKind.Http) { Status = 503 });

        using var response = await EnrichAsync(host, EnrichBodyWithLabel);
        var body = await ReadAsync(response);
        var property = body.GetProperty("property");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Njalsgade 21", property.GetProperty("address").GetString());
        Assert.Equal("København S", property.GetProperty("city").GetString());
        Assert.Equal(JsonValueKind.Null, property.GetProperty("estimatedValue").ValueKind);
        Assert.False(property.TryGetProperty("estimatedValueSignal", out _));
        Assert.Equal(AddressSamples.Slug, property.GetProperty("enrichmentData").GetProperty("slug").GetString());
        Assert.Equal(0, body.GetProperty("registeredLoans").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("suggestedBank").ValueKind);
        Assert.Empty(host.Cache.Stored);
    }

    [Fact]
    public async Task Enrich_answers_200_with_the_facts_and_no_loans_unstored_when_the_provider_answered_in_part()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Provider.Property = AddressProviderResults.Partial(AddressSamples.Property with { RegisteredLoans = [] });

        using var response = await EnrichAsync(host, EnrichBody);
        var body = await ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Ejerlejlighed", body.GetProperty("property").GetProperty("propertyType").GetString());
        Assert.Equal(0, body.GetProperty("registeredLoans").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("suggestedBank").ValueKind);
        Assert.Empty(host.Cache.Stored);
    }

    [Fact]
    public async Task Enrich_suggests_the_bank_from_the_list_as_it_is_now_for_a_cached_property()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Cache.Cached = AddressSamples.Property;
        host.Banks.Stored = SubmittingBankListed;

        using var first = await EnrichAsync(host, EnrichBody);
        host.Banks.Stored = new([new BankOption("Spar Danmark", AddressSamples.MortgageSubmitterCvr)], DateTimeOffset.UnixEpoch);
        using var second = await EnrichAsync(host, EnrichBody);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("Sparekassen Danmark", (await ReadAsync(first)).GetProperty("suggestedBank").GetProperty("name").GetString());
        Assert.Equal("Spar Danmark", (await ReadAsync(second)).GetProperty("suggestedBank").GetProperty("name").GetString());
        Assert.Empty(host.Provider.LookedUp);
        Assert.Empty(host.Cache.Stored);
    }

    [Fact]
    public async Task Enrich_answers_200_with_the_loans_and_no_suggested_bank_and_raises_one_error_when_the_bank_list_cannot_be_read()
    {
        await using var host = await AddressApiHost.StartAsync();
        host.Banks.ReadFailure = new InternalErrorException(OnboardingMessages.BanksReadFailed);

        using var response = await EnrichAsync(host, EnrichBody);
        var body = await ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, body.GetProperty("registeredLoans").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("suggestedBank").ValueKind);
        var issue = Assert.Single(host.Issues.Captured);
        Assert.Equal((IssueLevel.Error, AddressEndpoints.BankListUnreadableIssue), (issue.Level, issue.Message));
        Assert.Equal(
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["reason"] = "list_unreadable" },
            issue.Context);
    }

    [Fact]
    public async Task Enrich_answers_400_with_its_own_message_for_a_whitespace_slug()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(host, """{"slug":"   "}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", "slug is required"), await ErrorAsync(response));
        Assert.Empty(host.Provider.LookedUp);
    }

    [Fact]
    public async Task Enrich_answers_400_with_its_own_message_for_a_slug_the_provider_could_not_have_issued()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(host, """{"slug":"a/b"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", AddressMessages.SlugMalformed), await ErrorAsync(response));
        Assert.Empty(host.Provider.LookedUp);
    }

    [Theory]
    [InlineData("{}", "an absent slug")]
    [InlineData("""{"slug":null}""", "an explicit null")]
    [InlineData("""{"slug":""}""", "an empty slug")]
    [InlineData("""{"slug":42}""", "a slug that is not a string")]
    public async Task Enrich_answers_400_for(string body, string reason)
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(host, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorAsync(response)).Code);
        Assert.Empty(host.Provider.LookedUp);
        Assert.NotEmpty(reason);
    }

    [Fact]
    public async Task Enrich_answers_the_providers_address_over_the_echoed_display_label()
    {
        await using var host = await AddressApiHost.StartAsync();

        using var response = await EnrichAsync(
            host, $$"""{"slug":"{{AddressSamples.Slug}}","displayLabel":"Something Else 9, 9999 Nowhere"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "Njalsgade 21",
            (await ReadAsync(response)).GetProperty("property").GetProperty("address").GetString());
    }

    private static Task<HttpResponseMessage> SearchAsync(AddressApiHost host, string query) =>
        host.Client.GetAsync(
            new Uri($"{SearchPath}?query={Uri.EscapeDataString(query)}", UriKind.Relative),
            Cancellation);

    private static Task<HttpResponseMessage> EnrichAsync(AddressApiHost host, string body) =>
        host.Client.SendAsync(AddressApiHost.Post(EnrichPath, body), Cancellation);

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation)).RootElement.Clone();

    private static async Task<(string Code, string Message)> ErrorAsync(HttpResponseMessage response)
    {
        var error = (await ReadAsync(response)).GetProperty("error");

        return (error.GetProperty("code").GetString()!, error.GetProperty("message").GetString()!);
    }
}
