using System.Diagnostics;
using System.Net;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Xunit;
using static FinoboPlatform.UnitTests.Support.Hosts.RaadtilboligTestHost;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>
/// The Raadtilbolig client: what it sends and what each failure becomes, through the real
/// registration, retry pipeline and call deadline with a handler at the socket.
/// </summary>
public sealed class RaadtilboligClientTests
{
    /// <summary>Bounds a call that should have hit its deadline, so a hang fails instead of stalling the suite.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);

    private const string TypedQuery = "Ærøvej 4, 5000 Odense C";

    private const string Slug = "aeroevej-4-5000-odense-c";

    private static readonly PropertyFacts LanevejFacts =
        new() { PublicValuation = 1_452_000, PublicValuationYear = 2022, LastPurchaseDate = new(2012, 10, 24), ConstructionYear = 1968 };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The recorded <c>/v3/bolig</c> answers, scrubbed, and the facts each holds.</summary>
    public static TheoryData<string, PropertyFacts> RecordedFacts => new()
    {
        { "house-with-variable-mortgage.json", LanevejFacts },
        { "mortgage-and-bank-loans.json", new() { PublicValuation = 1_298_000, PublicValuationYear = 2024, LastPurchaseDate = null, ConstructionYear = 1964 } },
        { "apartment.json", new() { PublicValuation = 2_890_000, PublicValuationYear = 2020, LastPurchaseDate = new(2022, 6, 10), ConstructionYear = 1936 } },
    };

    /// <summary>The recorded answers and the loans each publishes; the old bank lien at a balance of 0 is left out.</summary>
    public static TheoryData<string, RegisteredLoan[]> RecordedLoans => new()
    {
        { "apartment.json", [] },
        {
            "house-with-variable-mortgage.json",
            [
                AddressFixtures.Loan(LoanCategories.Mortgage, 1_654_000m, 3.45m, 30) with
                {
                    RateType = LoanRateTypes.Variable,
                    RefinancingDate = new(2028, 1, 1),
                    Lender = "Jyske Realkredit",
                    LenderCvr = "13409838",
                    RegistrationSubmitterCvr = "17616617",
                },
            ]
        },
        {
            "mortgage-and-bank-loans.json",
            [
                AddressFixtures.Loan(LoanCategories.Mortgage, 641_000m, 4.1m, 30) with
                {
                    RateType = LoanRateTypes.Variable,
                    RefinancingDate = new(2031, 10, 1),
                    Lender = "Totalkredit",
                    LenderCvr = "21832278",
                    RegistrationSubmitterCvr = "64806815",
                },
                AddressFixtures.Loan(LoanCategories.BankLoan, 368_000m, 5.01m, 10) with
                {
                    RateType = LoanRateTypes.Variable,
                    Lender = "Sparekassen Danmark",
                    LenderCvr = "64806815",
                    RegistrationSubmitterCvr = "64806815",
                },
            ]
        },
    };

    /// <summary>Matched answers for the loans no recording holds any more, and the loans each publishes.</summary>
    public static TheoryData<string, RegisteredLoan[]> InlineLoans => new()
    {
        {
            MatchedAnswerJson(RegistryObjectJson("property", FixedMortgage)),
            [
                AddressFixtures.Loan(LoanCategories.Mortgage, 1_611_000m, 4.38m, 26) with
                {
                    RateType = LoanRateTypes.Fixed,
                    Lender = "Jyske Realkredit",
                },
            ]
        },
        {
            MatchedAnswerJson(RegistryObjectJson("property", VariableMortgage, LienWithoutBalance, NewVariableMortgage, BankLoan)),
            [
                AddressFixtures.Loan(LoanCategories.Mortgage, 959_201.05m, 2.98m, 16) with
                {
                    RateType = LoanRateTypes.Variable,
                    RefinancingDate = new(2027, 4, 1),
                    Lender = "Totalkredit",
                },
                AddressFixtures.Loan(LoanCategories.Mortgage, 639_000m, 3.53m, 30) with
                {
                    RateType = LoanRateTypes.Variable,
                    RefinancingDate = new(2027, 7, 1),
                    Lender = "Totalkredit",
                },
                AddressFixtures.Loan(LoanCategories.BankLoan, 364_000m, 12.1m, 10) with
                {
                    RateType = LoanRateTypes.Variable,
                    Lender = "Sparekassen Danmark",
                },
            ]
        },
        {
            MatchedAnswerJson(RegistryObjectJson("property", Cita6Mortgage)),
            [
                AddressFixtures.Loan(LoanCategories.Mortgage, 1_850_000m, 3.1m, 27) with
                {
                    RateType = LoanRateTypes.Variable,
                    VariableSubtype = LoanVariableSubtypes.FKort,
                    RefinancingDate = new(2028, 1, 1),
                    Lender = "Eksempel Realkredit",
                },
            ]
        },
    };

    /// <summary>Answers without a property, with no candidates and with candidates of every kind, and the types the miss names.</summary>
    public static TheoryData<string, string[]> MissCandidates => new()
    {
        { """{"address_link_status":"unresolved","property":null,"registry_objects":[]}""", [] },
        {
            """
            {"address_link_status":"unresolved","property":null,"registry_objects":[],
             "property_candidates":[{"property_type":"plot"},{"property_type":"future_unknown_type"},{"property_type":null},null]}
            """,
            ["plot"]
        },
    };

    /// <summary>Matched answers that leave out, in turn, the registry records, a record's kind and a record's loans.</summary>
    public static TheoryData<string> AnswersWithoutRegistryLoans => new()
    {
        $$"""{"address_link_status":"matched","property":{{LanevejProperty}},"property_candidates":[]}""",
        MatchedAnswerJson($$"""{"registry_uuid":"00000000-0000-4000-8000-000000000001","registrations":[],"loans":[{{VariableMortgage}}]}"""),
        MatchedAnswerJson("""{"registry_uuid":"00000000-0000-4000-8000-000000000001","registry_kind":"property","registrations":[]}"""),
    };

    [Fact]
    public async Task An_autocomplete_call_goes_out_url_encoded_and_bearing_the_token()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, "[]"));

        await host.Provider.SearchAsync("Njalsgade 21", Cancellation);
        var call = ApiCall(host);

        // AbsoluteUri rather than ToString(), which hands back the unescaped form
        // and would pass whether the space had been encoded or not.
        Assert.Equal(
            "https://api.raadtilbolig.dk/v3/autocomplete/Njalsgade%2021",
            call.Uri.AbsoluteUri);
        Assert.Equal("Bearer test-token", call.Authorization);
    }

    [Fact]
    public async Task An_autocomplete_call_is_traced_with_its_template_in_place_of_the_typed_address()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, "[]"));

        await host.Provider.SearchAsync("Njalsgade 21", Cancellation);

        Assert.Equal("https://api.raadtilbolig.dk/v3/autocomplete/{query}", ApiCall(host).SpanUrl);
    }

    [Fact]
    public async Task A_property_call_goes_to_the_bolig_path()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, MatchedAnswerJson()));

        await host.Provider.FindPropertyAsync("lanevej-4-4000-roskilde", Cancellation);

        Assert.Equal(
            "https://api.raadtilbolig.dk/v3/bolig/lanevej-4-4000-roskilde",
            ApiCall(host).Uri.ToString());
    }

    [Theory]
    [MemberData(nameof(RecordedFacts))]
    public async Task A_recorded_property_keeps_the_providers_facts(string recording, PropertyFacts facts)
    {
        var logger = new RecordingLogger<RaadtilboligClient>();
        using var host = RaadtilboligTestHost.With(
            IssuingThen(HttpStatusCode.OK, RecordedResponses.Read("RaadtilboligBolig", recording)),
            logger);

        var propertyLookup = await host.Provider.FindPropertyAsync("recorded-slug", Cancellation);

        Assert.Equal(facts, propertyLookup.Value?.Facts);
        Assert.True(propertyLookup.IsComplete);
        Assert.Empty(logger.Entries);
    }

    // Synthetic: house-with-variable-mortgage.json's facts in the outage answer the spec describes, since no outage was recorded.
    [Fact]
    public async Task An_outage_answer_keeps_the_facts_without_loans_and_logs_one_warning_with_the_code_alone()
    {
        var logger = new RecordingLogger<RaadtilboligClient>();
        using var host = RaadtilboligTestHost.With(
            IssuingThen(HttpStatusCode.OK, RecordedResponses.Read("RaadtilboligBolig", "tinglysning-unavailable.json")),
            logger);

        var found = await host.Provider.FindPropertyAsync("lanevej-4-4000-roskilde", Cancellation);
        var line = Assert.Single(logger.Entries);

        Assert.Equal(AddressProviderFailureKind.Incomplete, found.Failure?.Kind);
        Assert.Equal(LanevejFacts, found.Value?.Facts);
        Assert.Empty(found.Value!.RegisteredLoans);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal("tinglysning_unavailable", line.Fields["ProviderErrorCode"]);
        Assert.DoesNotContain("lanevej", line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Tinglysning is unavailable", line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_error_with_any_code_drops_the_loans_sent_beside_it()
    {
        var logger = new RecordingLogger<RaadtilboligClient>();
        var answer = $$"""
            {"address_link_status":"matched","property":{{LanevejProperty}},"property_candidates":[],
             "registry_objects":[{{RegistryObjectJson("property", VariableMortgage)}}],
             "error":{"code":"registry_lagging","message":"Provider text"}
            }
            """;
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, answer), logger);

        var found = await host.Provider.FindPropertyAsync("lanevej-4-4000-roskilde", Cancellation);

        Assert.Equal(AddressProviderFailureKind.Incomplete, found.Failure?.Kind);
        Assert.Equal("Lånevej 4", found.Value?.Address);
        Assert.Empty(found.Value!.RegisteredLoans);
        Assert.Equal("registry_lagging", Assert.Single(logger.Entries).Fields["ProviderErrorCode"]);
    }

    [Fact]
    public async Task An_error_on_an_answer_without_a_property_is_a_miss_that_still_logs_its_code()
    {
        var logger = new RecordingLogger<RaadtilboligClient>();
        const string answer = """
            {"address_link_status":"not_found","property":null,"property_candidates":[],"registry_objects":[],
             "error":{"code":"tinglysning_unavailable","message":"Provider text"}}
            """;
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, answer), logger);

        var found = await host.Provider.FindPropertyAsync("lanevej-4-4000-roskilde", Cancellation);
        var line = Assert.Single(logger.Entries);

        Assert.Null(found.Value);
        Assert.Null(found.Failure);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal("tinglysning_unavailable", line.Fields["ProviderErrorCode"]);
    }

    [Theory]
    [MemberData(nameof(RecordedLoans))]
    public async Task A_recorded_property_keeps_its_mortgages_and_bank_loans_with_a_balance(
        string recording,
        RegisteredLoan[] loans) =>
        Assert.Equal(loans, await LoansAnsweredAsync(RecordedResponses.Read("RaadtilboligBolig", recording)));

    [Theory]
    [MemberData(nameof(InlineLoans))]
    public async Task A_matched_property_keeps_its_mortgages_and_bank_loans_with_a_balance_in_the_providers_order(
        string answer,
        RegisteredLoan[] loans) =>
        Assert.Equal(loans, await LoansAnsweredAsync(answer));

    [Theory]
    [InlineData("21832278", "21832278")]
    [InlineData("21832278.0", null)]
    [InlineData("\"DK21832278\"", null)]
    [InlineData("\"\"", null)]
    [InlineData("2183227800000", null)]
    [InlineData("""{"cvr":21832278}""", null)]
    public async Task Only_a_CVR_sent_as_an_integer_binds_and_any_other_value_still_publishes_its_loan(string vat, string? cvr)
    {
        var mortgage = $$"""
            {"loan_type":"Realkredit lån","principal_balance":641000.0,"lender_vat":{{vat}},"registration_submitter_vat":{{vat}}}
            """;

        var loan = Assert.Single(await LoansAnsweredAsync(MatchedAnswerJson(RegistryObjectJson("property", mortgage))));

        Assert.Equal(cvr, loan.LenderCvr);
        Assert.Equal(cvr, loan.RegistrationSubmitterCvr);
    }

    // The property record carries loans here, so only the link status keeps them out.
    [Theory]
    [InlineData("unresolved")]
    [InlineData("not_found")]
    public async Task An_unmatched_property_is_found_without_its_loans(string status)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, CooperativeAnswerJson(status, AndelsvejProperty)));

        var found = await host.Provider.FindPropertyAsync("andelsvej-3-5000-odense-c", Cancellation);

        Assert.Equal(("Andelsvej 3", 74), (found.Value?.Address, found.Value?.SquareMeters));
        Assert.Empty(found.Value!.RegisteredLoans);
    }

    [Fact]
    public async Task A_cooperative_address_with_no_single_property_binds_as_a_miss()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, CooperativeAnswerJson("unresolved", "null")));

        var found = await host.Provider.FindPropertyAsync("andelsvej-3-st-tv-5000-odense-c", Cancellation);

        Assert.Null(found.Failure);
        Assert.Null(found.Value);
    }

    [Theory]
    [MemberData(nameof(AnswersWithoutRegistryLoans))]
    public async Task A_matched_answer_missing_its_registry_records_their_kind_or_their_loans_is_found_without_loans(string answer) =>
        Assert.Empty(await LoansAnsweredAsync(answer));

    [Theory]
    [InlineData("matched", false)]
    [InlineData("unresolved", true)]
    [InlineData("not_found", false)]
    public async Task An_answer_without_a_property_is_a_miss_rather_than_a_failure_unresolved_only_on_that_link(
        string status,
        bool unresolved)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(
            HttpStatusCode.OK,
            AnswerJson(status, "null", RegistryObjectJson("property", VariableMortgage))));

        var found = await host.Provider.FindPropertyAsync("lanevej-4-4000-roskilde", Cancellation);

        Assert.Null(found.Failure);
        Assert.Null(found.Value);
        Assert.Equal(unresolved, found.Miss?.IsUnresolved);
    }

    // Synthetic, shaped as the andelsbolig answer checked by hand in production: the cooperative and the flat.
    [Fact]
    public async Task An_unresolved_cooperative_is_a_miss_naming_the_type_of_each_candidate()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen(HttpStatusCode.OK, RecordedResponses.Read("RaadtilboligBolig", "cooperative-unresolved.json")));

        var found = await host.Provider.FindPropertyAsync("kildevej-7-2-tv-5000-odense-c", Cancellation);

        Assert.Null(found.Failure);
        Assert.Null(found.Value);
        var miss = Assert.IsType<AddressProviderMiss>(found.Miss);
        Assert.True(miss.IsUnresolved);
        Assert.Equal(["housing_cooperative", "housing_cooperative"], miss.CandidateTypes);
    }

    [Theory]
    [MemberData(nameof(MissCandidates))]
    public async Task A_miss_names_only_the_candidate_types_this_build_knows_and_needs_no_candidates(
        string answer,
        string[] candidateTypes)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, answer));

        var found = await host.Provider.FindPropertyAsync("lanevej-4-4000-roskilde", Cancellation);

        Assert.Null(found.Failure);
        Assert.Equal(candidateTypes, found.Miss?.CandidateTypes);
    }

    [Theory]
    [InlineData("property", 1)]
    [InlineData("ideal_share", 0)]
    [InlineData("cooperative", 0)]
    [InlineData("main_property", 0)]
    public async Task Only_a_property_record_carries_the_owners_loans(string kind, int count) =>
        Assert.Equal(count, (await LoansAnsweredAsync(MatchedAnswerJson(RegistryObjectJson(kind, VariableMortgage)))).Count);

    [Fact]
    public async Task Every_property_record_counts_in_the_providers_order_and_no_other_record_does()
    {
        var answer = MatchedAnswerJson(
            RegistryObjectJson("main_property", Cita6Mortgage),
            RegistryObjectJson("property", VariableMortgage),
            RegistryObjectJson("ideal_share", FixedMortgage),
            RegistryObjectJson("property", BankLoan));

        var loans = await LoansAnsweredAsync(answer);

        Assert.Equal(["Totalkredit", "Sparekassen Danmark"], loans.Select(loan => loan.Lender));
    }

    [Fact]
    public async Task An_empty_or_dot_only_segment_never_reaches_the_provider()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, "[]"));

        var empty = await host.Provider.SearchAsync("   ", Cancellation);
        var dots = await host.Provider.FindPropertyAsync("..", Cancellation);

        Assert.Equal(AddressProviderFailureKind.NotFound, empty.Failure?.Kind);
        Assert.Equal(AddressProviderFailureKind.NotFound, dots.Failure?.Kind);
        Assert.Empty(host.Handler.Requests);
    }

    [Theory]
    [InlineData("Ærøskøbing Havn 10A")]
    [InlineData("Sankt Hans' Gade 4")]
    [InlineData("Sankt Hans\u2019 Gade 4")]
    [InlineData("Sankt Hans\u2018 Gade 4")]
    [InlineData("Sankt Hans` Gade 4")]
    [InlineData("Christian IV\u00B4s Allé")]
    [InlineData("Vestergade 6\u20138")]
    [InlineData("Vestergade 12\u00BD, 2. tv")]
    [InlineData("Kongevej 3 (baghus) & 5")]
    [InlineData("Alle\u0301gade 3")]
    [InlineData("Vestergade \u0661\u0662")]
    public void A_query_of_address_characters_is_accepted(string query)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, "[]"));

        Assert.True(host.Provider.AcceptsQuery(query));
    }

    [Theory]
    [InlineData("njalsgade 21/1")]
    [InlineData("100% njalsgade")]
    [InlineData("<script>njalsgade")]
    [InlineData("njalsgade\u200B21")]
    [InlineData("    ")]
    [InlineData("....")]
    public void A_query_outside_what_an_address_holds_is_refused(string query)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, "[]"));

        Assert.False(host.Provider.AcceptsQuery(query));
    }

    [Theory]
    [InlineData("njalsgade-21-2300-kobenhavn-s")]
    [InlineData("aeroskobing-havn-10a-aeroskobing-5970-aeroskobing")]
    public void A_slug_in_the_providers_alphabet_is_accepted(string slug)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, "[]"));

        Assert.True(host.Provider.AcceptsSlug(slug));
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("100%-vej")]
    [InlineData("..")]
    [InlineData("-")]
    [InlineData("---")]
    [InlineData("Njalsgade-21-2300-kobenhavn-s")]
    [InlineData("udbyhøjvej-10-8930-randers-nø")]
    [InlineData("h.c.-andersens-boulevard-1-1553-kobenhavn-v")]
    public void A_slug_the_provider_could_not_have_issued_is_refused(string slug)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, "[]"));

        Assert.False(host.Provider.AcceptsSlug(slug));
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void A_query_and_a_slug_are_accepted_up_to_200_characters(int length, bool accepted)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, "[]"));

        Assert.Equal(accepted, host.Provider.AcceptsQuery(new string('a', length)));
        Assert.Equal(accepted, host.Provider.AcceptsSlug(new string('a', length)));
    }

    [Fact]
    public async Task A_refused_autocomplete_carries_its_status()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.InternalServerError, "upstream"));

        var found = await host.Provider.SearchAsync("Njalsgade", Cancellation);

        Assert.Null(found.Value);
        Assert.Equal(AddressProviderFailureKind.Http, found.Failure?.Kind);
        Assert.Equal(500, found.Failure?.Status);
    }

    [Fact]
    public async Task A_404_on_autocomplete_is_no_matches_rather_than_a_failure()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.NotFound, string.Empty));

        var found = await host.Provider.SearchAsync("nowhere", Cancellation);

        Assert.Null(found.Failure);
        Assert.Empty(found.Value!);
    }

    [Fact]
    public async Task A_404_on_a_property_is_no_such_property_rather_than_a_failure()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.NotFound, string.Empty));

        var found = await host.Provider.FindPropertyAsync("missing-slug", Cancellation);

        Assert.Null(found.Failure);
        Assert.Null(found.Value);
        Assert.Equal((false, 0), (found.Miss?.IsUnresolved, found.Miss?.CandidateTypes.Count));
    }

    [Fact]
    public async Task A_live_Danish_transfer_label_is_accepted_and_valued_as_a_sale()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, AnswerJson("matched", """
            {"address":"Ternevej 8 Udbyhoj, 8970 Havndal",
             "address_slug":"ternevej-8-udbyhoj-8970-havndal",
             "property_id":100012345,
             "property_type":"house",
             "current_transfer_type":"Almindelig fri handel",
             "current_purchase_price":2100000,
             "predicted_total_purchase_sum":null}
            """)));

        var found = await host.Provider.FindPropertyAsync("ternevej-8-udbyhoj-8970-havndal", Cancellation);

        Assert.Null(found.Failure);
        Assert.Equal(2_100_000, found.Value?.EstimatedValue);
    }

    [Fact]
    public async Task An_unknown_property_type_does_not_fail_a_search()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, """
            [{"query":"Testvej 1, 2300 København S",
              "address":{"slug":"test-slug","property_id":1,"property_type":"future_unknown_type",
                         "geometry":{"x":12.57,"y":55.66}}}]
            """));

        var found = await host.Provider.SearchAsync("test", Cancellation);

        Assert.Null(found.Failure);
        Assert.Equal("test-slug", Assert.Single(found.Value!).Id);
    }

    [Fact]
    public async Task An_autocomplete_row_without_a_property_id_is_a_suggestion()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, """
            [{"query":"Testvej 1, 2300 København S",
              "address":{"slug":"testvej-1-2300-kobenhavn-s","geometry":{"x":12.57,"y":55.66}}}]
            """));

        var found = await host.Provider.SearchAsync("testvej", Cancellation);

        Assert.Null(found.Failure);
        Assert.Equal("testvej-1-2300-kobenhavn-s", Assert.Single(found.Value!).Id);
    }

    [Fact]
    public async Task An_autocomplete_row_without_an_address_is_dropped_rather_than_failing_the_search()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, """
            [{"query":"Testvej 1, 2300 København S"},
             {"query":"Testvej 2, 2300 København S",
              "address":{"slug":"testvej-2-2300-kobenhavn-s","property_id":2,"geometry":{"x":12.57,"y":55.66}}}]
            """));

        var found = await host.Provider.SearchAsync("testvej", Cancellation);

        Assert.Null(found.Failure);
        Assert.Equal("testvej-2-2300-kobenhavn-s", Assert.Single(found.Value!).Id);
    }

    [Fact]
    public async Task A_property_payload_whose_shape_moved_is_reported_with_its_path()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, AnswerJson("matched", """{"address":123}""")));

        var found = await host.Provider.FindPropertyAsync("bad-shape", Cancellation);

        Assert.Null(found.Value);
        Assert.Equal(AddressProviderFailureKind.UnexpectedShape, found.Failure?.Kind);
        Assert.Contains("property.address:invalid_type", found.Failure!.Issues!);
    }

    [Fact]
    public async Task A_property_value_outside_the_decimal_range_is_a_shape_failure()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, AnswerJson("matched", """
            {"address":"Testvej 1",
             "address_slug":"testvej-1",
             "property_id":1,
             "predicted_total_purchase_sum":1e400}
            """)));

        var found = await host.Provider.FindPropertyAsync("testvej-1", Cancellation);

        Assert.Null(found.Value);
        Assert.Equal(AddressProviderFailureKind.UnexpectedShape, found.Failure?.Kind);
        Assert.Contains("property.predicted_total_purchase_sum:invalid_type", found.Failure!.Issues!);
    }

    [Fact]
    public async Task A_drifted_autocomplete_row_is_reported_by_its_index()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, """
            [{"query":"a","address":{"slug":"a-1-2300-by","property_id":1,"geometry":{"x":12.57,"y":55.66}}},
             {"query":"b","address":{"slug":42,"property_id":1,"geometry":{"x":12.57,"y":55.66}}}]
            """));

        var found = await host.Provider.SearchAsync("a", Cancellation);

        Assert.Equal(AddressProviderFailureKind.UnexpectedShape, found.Failure?.Kind);
        Assert.Contains("1.address.slug:invalid_type", found.Failure!.Issues!);
    }

    [Fact]
    public async Task A_property_payload_with_no_type_area_or_value_is_found_with_all_three_left_empty()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, MatchedAnswerJson()));

        var found = await host.Provider.FindPropertyAsync("lanevej-4-4000-roskilde", Cancellation);

        Assert.Null(found.Failure);
        Assert.Equal("100023456", found.Value?.BbrNumber);
        Assert.Equal(
            ((string?)null, (int?)null, (decimal?)null),
            (found.Value?.PropertyType, found.Value?.SquareMeters, found.Value?.EstimatedValue));
    }

    [Theory]
    [InlineData("""{"property":{"address":"Testvej 1","address_slug":"testvej-1"},"registry_objects":[]}""")]
    [InlineData("""{"address_link_status":"matched","property":{"address":"Testvej 1"},"registry_objects":[]}""")]
    public async Task A_property_payload_missing_a_required_field_is_a_shape_failure(string body)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, body));

        var found = await host.Provider.FindPropertyAsync("bad-shape", Cancellation);

        Assert.Equal(AddressProviderFailureKind.UnexpectedShape, found.Failure?.Kind);
    }

    [Theory]
    [InlineData(
        """{"address_link_status":"matched","property":{"address":null,"address_slug":"njalsgade-21-2300-kobenhavn-s"}}""",
        "property.address:invalid_type")]
    [InlineData(
        """{"address_link_status":"matched","property":{"address":"Njalsgade 21, 2300 København S","address_slug":null}}""",
        "property.address_slug:invalid_type")]
    [InlineData(
        """{"address_link_status":null,"property":{"address":"Njalsgade 21, 2300 København S","address_slug":"njalsgade-21-2300-kobenhavn-s"}}""",
        "address_link_status:invalid_type")]
    public async Task A_property_payload_with_a_null_address_slug_or_link_status_is_a_shape_failure(string body, string issue)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, body));

        var found = await host.Provider.FindPropertyAsync("njalsgade-21-2300-kobenhavn-s", Cancellation);

        Assert.Null(found.Value);
        Assert.Equal(AddressProviderFailureKind.UnexpectedShape, found.Failure?.Kind);
        Assert.Equal(issue, Assert.Single(found.Failure!.Issues!));
    }

    [Fact]
    public async Task An_autocomplete_row_with_a_null_slug_is_dropped_rather_than_failing_the_search()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, """
            [{"query":"Testvej 1, 2300 København S",
              "address":{"slug":null,"property_id":1,"geometry":{"x":12.57,"y":55.66}}},
             {"query":"Testvej 2, 2300 København S",
              "address":{"slug":"testvej-2-2300-kobenhavn-s","property_id":2,"geometry":{"x":12.57,"y":55.66}}}]
            """));

        var found = await host.Provider.SearchAsync("testvej", Cancellation);

        Assert.Null(found.Failure);
        Assert.Equal("testvej-2-2300-kobenhavn-s", Assert.Single(found.Value!).Id);
    }

    [Fact]
    public async Task A_body_that_is_not_JSON_is_a_body_failure()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, "<html>gateway</html>"));

        var found = await host.Provider.FindPropertyAsync("njalsgade-21-2300-kobenhavn-s", Cancellation);

        Assert.Equal(AddressProviderFailureKind.InvalidBody, found.Failure?.Kind);
    }

    [Fact]
    public async Task A_provider_that_never_answers_is_a_timeout()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen(async (_, token) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);

                throw new UnreachableException();
            }),
            configure: options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(50);
                options.TotalTimeout = TimeSpan.FromMilliseconds(200);
            });

        var found = await host.Provider
            .FindPropertyAsync("njalsgade-21-2300-kobenhavn-s", Cancellation)
            .WaitAsync(Guard, Cancellation);

        Assert.Equal(AddressProviderFailureKind.Timeout, found.Failure?.Kind);
    }

    // A pipeline timeout ends at the headers; HttpClient buffers the body after that. Search, since a property
    // lookup has no pipeline timeout.
    [Fact]
    public async Task A_provider_that_stalls_the_body_is_a_timeout_without_a_retry()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen((_, _) => Task.FromResult(RecordingHttpHandler.StalledBody())),
            configure: options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(50);
                options.TotalTimeout = TimeSpan.FromMilliseconds(200);
            });

        var found = await host.Provider.SearchAsync("njalsgade", Cancellation).WaitAsync(Guard, Cancellation);

        Assert.Equal(AddressProviderFailureKind.Timeout, found.Failure?.Kind);
        Assert.Single(host.ApiCalls);
    }

    [Fact]
    public async Task A_property_lookup_whose_body_stalls_is_a_timeout_at_the_call_deadline()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen((_, _) => Task.FromResult(RecordingHttpHandler.StalledBody())),
            configure: options => options.TotalTimeout = TimeSpan.FromMilliseconds(200));

        var found = await host.Provider
            .FindPropertyAsync("njalsgade-21-2300-kobenhavn-s", Cancellation)
            .WaitAsync(Guard, Cancellation);

        Assert.Equal(AddressProviderFailureKind.Timeout, found.Failure?.Kind);
        Assert.Single(host.ApiCalls);
    }

    [Fact]
    public async Task A_search_attempt_that_stalls_is_cut_off_and_retried()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen(async (request, token) =>
            {
                // Attempt 0 is the token call, so 1 is the first address call.
                if (request.Attempt == 1)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }

                return RecordingHttpHandler.Response(HttpStatusCode.OK, "[]");
            }),
            configure: options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(50);
                options.TotalTimeout = TimeSpan.FromSeconds(2);
            });

        var found = await host.Provider.SearchAsync("njalsgade", Cancellation).WaitAsync(Guard, Cancellation);

        Assert.Null(found.Failure);
        Assert.Equal(2, host.ApiCalls.Count);
    }

    [Fact]
    public async Task A_property_lookup_slower_than_a_search_attempt_is_answered_by_its_one_attempt()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen(async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250), token);

                return RecordingHttpHandler.Response(HttpStatusCode.OK, MatchedAnswerJson());
            }),
            configure: options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(50);
                options.TotalTimeout = TimeSpan.FromSeconds(2);
            });

        var found = await host.Provider
            .FindPropertyAsync("lanevej-4-4000-roskilde", Cancellation)
            .WaitAsync(Guard, Cancellation);

        Assert.Null(found.Failure);
        Assert.Single(host.ApiCalls);
    }

    [Fact]
    public async Task A_property_lookup_that_fails_fast_is_retried_once()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.ServiceUnavailable, "down"));

        var found = await host.Provider.FindPropertyAsync("njalsgade-21-2300-kobenhavn-s", Cancellation);

        Assert.Equal(503, found.Failure?.Status);
        Assert.Equal(2, host.ApiCalls.Count);
    }

    [Fact]
    public async Task A_retry_still_running_at_the_total_deadline_is_a_timeout()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen(async (request, token) =>
            {
                // Attempt 0 is the token call, so 1 is the first address call.
                if (request.Attempt == 1)
                {
                    return RecordingHttpHandler.Response(HttpStatusCode.ServiceUnavailable, "down");
                }

                await Task.Delay(Timeout.InfiniteTimeSpan, token);

                throw new UnreachableException();
            }),
            configure: options =>
            {
                options.AttemptTimeout = TimeSpan.FromMinutes(1);
                options.TotalTimeout = TimeSpan.FromMilliseconds(200);
            });

        var found = await host.Provider.SearchAsync("njalsgade", Cancellation).WaitAsync(Guard, Cancellation);

        Assert.Equal(AddressProviderFailureKind.Timeout, found.Failure?.Kind);
        Assert.Equal(2, host.ApiCalls.Count);
    }

    [Fact]
    public async Task A_caller_that_cancels_during_the_body_is_not_reported_as_an_outage()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen((_, _) => Task.FromResult(RecordingHttpHandler.StalledBody())),
            configure: options => options.TotalTimeout = TimeSpan.FromMinutes(1));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        caller.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Provider
            .FindPropertyAsync("njalsgade-21-2300-kobenhavn-s", caller.Token)
            .WaitAsync(Guard, Cancellation));
    }

    [Fact]
    public async Task A_transient_failure_on_a_safe_method_is_retried_once()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen(HttpStatusCode.ServiceUnavailable, "down"));

        var found = await host.Provider.SearchAsync("njalsgade", Cancellation);

        Assert.Equal(503, found.Failure?.Status);
        Assert.Equal(2, host.ApiCalls.Count);
    }

    [Fact]
    public async Task A_provider_rate_limit_is_answered_rather_than_retried()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.TooManyRequests, "slow down"));

        var found = await host.Provider.SearchAsync("njalsgade", Cancellation);

        Assert.Equal(AddressProviderFailureKind.Http, found.Failure?.Kind);
        Assert.Equal(429, found.Failure?.Status);
        Assert.Single(host.ApiCalls);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "refused", "http", 400)]
    [InlineData(HttpStatusCode.BadGateway, "down", "http", 502)]
    [InlineData(HttpStatusCode.OK, "not json", "invalid_body", null)]
    public async Task A_failed_call_is_logged_with_its_kind_its_status_and_the_query_or_slug_it_was_for(
        HttpStatusCode providerStatus,
        string body,
        string loggedKind,
        int? loggedStatus)
    {
        var logger = new RecordingLogger<RaadtilboligClient>();
        using var host = RaadtilboligTestHost.With(IssuingThen(providerStatus, body), logger);

        await host.Provider.SearchAsync(TypedQuery, Cancellation);
        await host.Provider.FindPropertyAsync(Slug, Cancellation);

        (object?, object?, object?, object?)[] expected =
            [(AddressOperation.Search, TypedQuery, loggedKind, loggedStatus), (AddressOperation.Enrich, Slug, loggedKind, loggedStatus)];
        Assert.Equal(
            expected,
            logger.Entries.Select(line => (line.Fields["Operation"], line.Fields["QueryOrSlug"], line.Fields["Kind"], line.Fields["Status"])));
        Assert.All(logger.Entries, line => Assert.Equal(LogLevel.Error, line.Level));
        Assert.All(logger.Entries, line => Assert.EndsWith($" for {line.Fields["QueryOrSlug"]}", line.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_call_that_answers_writes_no_failure_line()
    {
        var logger = new RecordingLogger<RaadtilboligClient>();
        using var host = RaadtilboligTestHost.With(
            IssuingThen((request, _) => Task.FromResult(RecordingHttpHandler.Response(
                HttpStatusCode.OK,
                request.Uri.AbsolutePath.Contains(RaadtilboligOptions.AutocompletePath, StringComparison.Ordinal) ? "[]" : MatchedAnswerJson()))),
            logger);

        Assert.NotNull((await host.Provider.SearchAsync(TypedQuery, Cancellation)).Value);
        Assert.NotNull((await host.Provider.FindPropertyAsync(Slug, Cancellation)).Value);
        Assert.Empty(logger.Entries);
    }

    private const string LanevejProperty =
        """{"address":"Lånevej 4, 4000 Roskilde","address_slug":"lanevej-4-4000-roskilde","property_id":100023456}""";

    // A fixed rate, four loans and an old lien with no balance, which the recorded properties no longer carry.
    private const string FixedMortgage = """
        {"loan_type":"Realkredit lån","loan_variant":"Fastforrentet","interest_rate":4.0,"remaining_loan_term":25.5,
         "contribution_rate":0.37999076323999326,"lender":"Jyske Realkredit","principal_balance":1611000.0,"refinance_date":null}
        """;

    private const string VariableMortgage = """
        {"loan_type":"Realkredit lån","loan_variant":"Variabelt","interest_rate":2.28,"remaining_loan_term":15.5,
         "contribution_rate":0.7,"lender":"Totalkredit","principal_balance":959201.05,"refinance_date":"2027-04-01"}
        """;

    private const string LienWithoutBalance = """
        {"loan_type":"Bank lån","loan_variant":"Variabelt","interest_rate":null,"remaining_loan_term":0.0,
         "contribution_rate":0.0,"lender":"AL Sydbank A/S","principal_balance":null,"refinance_date":null}
        """;

    private const string NewVariableMortgage = """
        {"loan_type":"Realkredit lån","loan_variant":"Variabelt","interest_rate":3.53,"remaining_loan_term":30.0,
         "contribution_rate":0.0,"lender":"Totalkredit","principal_balance":639000.0,"refinance_date":"2027-07-01"}
        """;

    private const string BankLoan = """
        {"loan_type":"Bank lån","loan_variant":"nationalbankensDiskonto","interest_rate":12.1,"remaining_loan_term":10.0,
         "contribution_rate":0.0,"lender":"Sparekassen Danmark","principal_balance":364000.0,"refinance_date":null}
        """;

    // Synthetic: no recorded answer has carried a CITA6 loan.
    private const string Cita6Mortgage = """
        {"loan_type":"Realkredit lån","loan_variant":"CITA6","interest_rate":2.36,"remaining_loan_term":27.25,
         "contribution_rate":0.7400000000000001,"lender":"Eksempel Realkredit","principal_balance":1850000.0,"refinance_date":"2028-01-01"}
        """;

    private const string AndelsvejProperty =
        """{"address":"Andelsvej 3, 5000 Odense C","address_slug":"andelsvej-3-5000-odense-c","weighted_area":74.0}""";

    private const string CooperativeMortgage = """
        {"loan_type":"Realkredit lån","loan_variant":"Fastforrentet","interest_rate":1.5,"remaining_loan_term":18.0,
         "contribution_rate":null,"lender":"Eksempel Realkredit","principal_balance":4200000.0,"refinance_date":null,"payment":null}
        """;

    // The shape a live andelsbolig answer has: unit candidates beside the property, a cooperative record
    // without loans, and a property record whose loans carry nulls.
    private static string CooperativeAnswerJson(string status, string property) =>
        $$"""
        {"address_link_status":"{{status}}","property":{{property}},
         "property_candidates":[
          {"address":"Andelsvej 3, st. tv, 5000 Odense C","address_slug":"andelsvej-3-st-tv-5000-odense-c",
           "point":{"x":10.39,"y":55.4},"address_slug_prefix":"and","property_id":null,"property_type":null,"scope":"unit"},
          {"address":"Andelsvej 3, st. tv, 5000 Odense C","address_slug":"andelsvej-3-st-tv-5000-odense-c",
           "point":{"x":10.39,"y":55.4},"address_slug_prefix":"and","property_id":null,
           "property_type":"housing_cooperative","scope":"unit"},
          {"address":"Andelsvej 3, 5000 Odense C","address_slug":"andelsvej-3-5000-odense-c",
           "point":{"x":10.39,"y":55.4},"address_slug_prefix":"and","property_id":100078901,
           "property_type":"owner_apartment","scope":"property"}],
         "selected_registry_uuid":null,
         "registry_objects":[
          {"registry_uuid":"00000000-0000-4000-8000-000000000004","registry_kind":"cooperative","property_id":null,
           "registrations":[],"loans":[]},
          {"registry_uuid":"00000000-0000-4000-8000-000000000005","registry_kind":"property","property_id":100078901,
           "registrations":[],"loans":[{{CooperativeMortgage}},{{CooperativeMortgage}},{{CooperativeMortgage}}]}]}
        """;

    private static string AnswerJson(string status, string property, params string[] registryObjects) =>
        $$"""
        {"address_link_status":"{{status}}","property":{{property}},"property_candidates":[],
         "selected_registry_uuid":null,"registry_objects":[{{string.Join(',', registryObjects)}}]}
        """;

    private static string MatchedAnswerJson(params string[] registryObjects) => AnswerJson("matched", LanevejProperty, registryObjects);

    private static string RegistryObjectJson(string kind, params string[] loans) =>
        $$"""
        {"registry_uuid":"00000000-0000-4000-8000-000000000001","registry_kind":"{{kind}}",
         "registrations":[],"loans":[{{string.Join(',', loans)}}]}
        """;

    private static async Task<IReadOnlyList<RegisteredLoan>> LoansAnsweredAsync(string answer)
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, answer));

        var found = await host.Provider.FindPropertyAsync("lanevej-4-4000-roskilde", Cancellation);

        return Assert.IsAssignableFrom<IReadOnlyList<RegisteredLoan>>(found.Value?.RegisteredLoans);
    }

    private static RecordedRequest ApiCall(RaadtilboligTestHost host) => Assert.Single(host.ApiCalls);
}
