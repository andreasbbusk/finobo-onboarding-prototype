using System.Text.Json;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;
using FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>Turning the provider's payloads into the shapes the contract publishes.</summary>
public sealed class RaadtilboligMapperTests
{
    [Fact]
    public void An_autocomplete_row_becomes_a_suggestion_keyed_by_its_slug()
    {
        var row = Row("Njalsgade 21, 2300 København S", "njalsgade-21-2300-kobenhavn-s");

        var suggestion = RaadtilboligMapper.ToSuggestion(row, "njalsgade 21");

        Assert.NotNull(suggestion);
        Assert.Equal("njalsgade-21-2300-kobenhavn-s", suggestion.Id);
        Assert.Equal("Njalsgade 21, 2300 København S", suggestion.DisplayLabel);
        Assert.Equal("Njalsgade 21", suggestion.Address);
        Assert.Equal(2300, suggestion.ZipCode);
        Assert.Equal("København S", suggestion.City);
    }

    [Fact]
    public void The_provider_text_wins_over_the_folded_slug()
    {
        var row = Row("Udbyhøjvej 10, 8930 Randers NØ", "udbyhojvej-10-8930-randers-no");

        var suggestion = RaadtilboligMapper.ToSuggestion(row, "udbyhøjvej");

        Assert.NotNull(suggestion);
        Assert.Equal("Udbyhøjvej 10, 8930 Randers NØ", suggestion.DisplayLabel);
        Assert.Equal("Udbyhøjvej 10", suggestion.Address);
        Assert.Equal("Randers NØ", suggestion.City);
    }

    [Fact]
    public void A_row_whose_text_is_not_an_address_falls_back_to_the_slug()
    {
        var row = Row("njalsgade 21", "njalsgade-21-2300-kobenhavn-s");

        var suggestion = RaadtilboligMapper.ToSuggestion(row, "njalsgade 21");

        Assert.NotNull(suggestion);
        Assert.Equal("Njalsgade 21, 2300 Kobenhavn S", suggestion.DisplayLabel);
        Assert.Equal("Kobenhavn S", suggestion.City);
    }

    [Fact]
    public void A_row_with_neither_a_readable_text_nor_a_readable_slug_echoes_the_query()
    {
        var row = Row("njalsgade", "njalsgade");

        var suggestion = RaadtilboligMapper.ToSuggestion(row, "  njalsgade  ");

        Assert.NotNull(suggestion);
        Assert.Equal("njalsgade", suggestion.DisplayLabel);
        Assert.Equal("njalsgade", suggestion.Address);
        Assert.Equal(0, suggestion.ZipCode);
        Assert.Equal(string.Empty, suggestion.City);
    }

    [Fact]
    public void A_row_the_provider_matched_no_address_for_is_no_suggestion() =>
        Assert.Null(RaadtilboligMapper.ToSuggestion(
            new AutocompleteQueryV3 { Query = "njalsgade", Address = null },
            "njalsgade"));

    [Theory]
    [InlineData("")]
    [InlineData("Njalsgade-21-2300-kobenhavn-s")]
    public void A_row_whose_slug_enrich_would_refuse_is_no_suggestion(string slug) =>
        Assert.Null(RaadtilboligMapper.ToSuggestion(Row("Njalsgade 21, 2300 København S", slug), "njalsgade 21"));

    [Fact]
    public void A_property_payload_becomes_an_enriched_property_with_its_provenance()
    {
        var property = Enriched(Njalsgade());

        Assert.Equal("Njalsgade 21", property.Address);
        Assert.Equal(2300, property.ZipCode);
        Assert.Equal("København S", property.City);
        Assert.Equal("Ejerlejlighed", property.PropertyType);
        Assert.Equal(92, property.SquareMeters);
        Assert.Equal(3_850_000, property.EstimatedValue);
        Assert.Equal("avm", property.EstimatedValueSignal);
        Assert.Equal("100012345", property.BbrNumber);
        Assert.Equal("raadtilbolig", Provenance(property, "provider"));
        Assert.Equal("rtb-v1", Provenance(property, "formulaVersion"));
        Assert.Equal("njalsgade-21-2300-kobenhavn-s", Provenance(property, "slug"));
        Assert.Equal("avm", Provenance(property, "signal"));
        Assert.Equal("owner_apartment", Provenance(property, "propertyType"));
    }

    [Fact]
    public void A_public_valuation_is_published_in_English_while_the_blob_keeps_its_own_spelling()
    {
        var property = Enriched(Njalsgade() with
        {
            PredictedTotalPurchaseSum = null,
            CurrentPurchasePrice = 3_000_000,
            CurrentTransferType = "normal_free_market",
        });
        var valuedOnly = Enriched(Njalsgade() with
        {
            PredictedTotalPurchaseSum = null,
            CurrentPurchasePrice = null,
            LatestPropertyValuation = 2_400_000,
        });

        Assert.Equal("last_sale", property.EstimatedValueSignal);
        Assert.Equal("public_valuation", valuedOnly.EstimatedValueSignal);
        Assert.Equal("vur", Provenance(valuedOnly, "signal"));
    }

    [Fact]
    public void A_property_with_no_estimate_publishes_no_signal()
    {
        var property = Enriched(Njalsgade() with
        {
            PredictedTotalPurchaseSum = null,
            CurrentPurchasePrice = null,
            LatestPropertyValuation = null,
        });

        Assert.Null(property.EstimatedValue);
        Assert.Null(property.EstimatedValueSignal);
        Assert.DoesNotContain("estimatedValueSignal", JsonSerializer.Serialize(property), StringComparison.Ordinal);
    }

    [Fact]
    public void An_enriched_property_carries_no_value_source()
    {
        var property = Enriched(Njalsgade());

        Assert.Null(property.EstimatedValueSource);
        Assert.DoesNotContain("estimatedValueSource", JsonSerializer.Serialize(property), StringComparison.Ordinal);
    }

    [Fact]
    public void A_property_type_this_build_does_not_know_becomes_no_type()
    {
        var property = Enriched(
            Njalsgade() with { PropertyType = "future_unknown_type" });

        Assert.Null(property.PropertyType);
        Assert.Null(Provenance(property, "propertyType"));
    }

    [Theory]
    [InlineData("house", "Villa")]
    [InlineData("owner_apartment", "Ejerlejlighed")]
    [InlineData("building_on_leased_plot", "Bygning på lejet grund")]
    public void Known_property_types_are_labelled_in_Danish(string type, string label) =>
        Assert.Equal(label, PropertyTypes.Label(type));

    [Fact]
    public void The_stated_postcode_and_town_win_over_the_parsed_ones()
    {
        var property = Enriched(
            Njalsgade() with { PostalCode = "2450", City = "København SV" });

        Assert.Equal(2450, property.ZipCode);
        Assert.Equal("København SV", property.City);
    }

    [Fact]
    public void A_payload_with_no_readable_address_keeps_what_it_can()
    {
        var property = Enriched(new HousingPropertyV3
        {
            Address = "Ukendt vej 1, Grønland",
            AddressSlug = "ukendt",
            PropertyId = null,
            PostalCode = null,
            City = null,
        });

        Assert.Equal("Ukendt vej 1", property.Address);
        Assert.Equal(0, property.ZipCode);
        Assert.Equal(string.Empty, property.City);
        Assert.Null(property.BbrNumber);
    }

    [Fact]
    public void A_payload_whose_address_opens_with_a_comma_keeps_an_empty_street()
    {
        var property = Enriched(new HousingPropertyV3
        {
            Address = ",Grønland",
            AddressSlug = "ukendt",
            PropertyId = null,
            PostalCode = "2300",
            City = null,
        });

        Assert.Equal(string.Empty, property.Address);
        Assert.Equal(2300, property.ZipCode);
    }

    // Ties round up, so 9999.5 is 10 000 and over the cap, while -0.5 is 0.
    [Theory]
    [InlineData(9_999.4, 9_999)]
    [InlineData(9_999.5, null)]
    [InlineData(-0.5, 0)]
    [InlineData(-0.6, null)]
    public void An_area_the_contract_cannot_take_is_an_unknown_size(double area, int? expected) =>
        Assert.Equal(expected, Enriched(Njalsgade() with { WeightedArea = area }).SquareMeters);

    [Theory]
    [InlineData(0)]
    [InlineData(10_000)]
    public void A_year_no_date_can_hold_is_an_unknown_year(double year)
    {
        var facts = Enriched(
            Njalsgade() with { LatestValuationYear = year, BuildingConstructionYear = year, LatestPropertyValuation = 1 }).Facts;

        Assert.NotNull(facts);
        Assert.Equal(1, facts.PublicValuation);
        Assert.Null(facts.PublicValuationYear);
        Assert.Null(facts.ConstructionYear);
    }

    [Theory]
    [InlineData("Ejerpantebrev")]
    [InlineData(null)]
    public void A_loan_of_another_type_is_left_out(string? loanType) =>
        Assert.Empty(LoansOf(Mortgage() with { LoanType = loanType }));

    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    [InlineData(0.004)]
    public void A_loan_whose_balance_is_missing_or_rounds_to_0_is_left_out(double? balance) =>
        Assert.Empty(LoansOf(Mortgage() with { PrincipalBalance = (decimal?)balance }));

    [Fact]
    public void The_remaining_debt_is_rounded_to_two_decimals() =>
        Assert.Equal(
            959_201.07m,
            Assert.Single(LoansOf(Mortgage() with { PrincipalBalance = 959_201.065m })).RemainingDebt);

    [Fact]
    public void A_loan_field_the_provider_did_not_send_is_null() =>
        Assert.Equal(
            AddressFixtures.Loan(LoanCategories.BankLoan, 364_000m, null, null),
            Assert.Single(LoansOf(new HousingLoan { LoanType = LoanTypes.BankLoan, PrincipalBalance = 364_000m })));

    [Theory]
    [InlineData(4.0, 0.38, 4.38)]
    [InlineData(4.0, 0.365, 4.37)]
    [InlineData(12.1, null, null)]
    [InlineData(null, 0.5, null)]
    public void The_rate_is_interest_plus_contribution_to_two_decimals(
        double? interest,
        double? contribution,
        double? rate)
    {
        var loan = Mortgage() with
        {
            InterestRatePercent = (decimal?)interest,
            ContributionRatePercent = (decimal?)contribution,
        };

        Assert.Equal((decimal?)rate, Assert.Single(LoansOf(loan)).InterestRate);
    }

    [Theory]
    [InlineData(26.5, 27)]
    [InlineData(26.49, 26)]
    [InlineData(0, 0)]
    [InlineData(50, 50)]
    [InlineData(50.5, 30)]
    [InlineData(-1, 30)]
    public void The_remaining_term_is_rounded_to_years_the_contract_takes(double term, int years) =>
        Assert.Equal(
            years,
            Assert.Single(LoansOf(Mortgage() with { RemainingLoanTermYears = (decimal)term })).RemainingTermYears);

    [Theory]
    [InlineData("Fastforrentet", LoanRateTypes.Fixed, null)]
    [InlineData("CITA6", LoanRateTypes.Variable, LoanVariableSubtypes.FKort)]
    [InlineData("Variabelt", LoanRateTypes.Variable, null)]
    [InlineData("F5", LoanRateTypes.Variable, null)]
    [InlineData("CIBOR3", LoanRateTypes.Variable, null)]
    [InlineData("EnUkendtVariant", LoanRateTypes.Variable, null)]
    [InlineData(null, null, null)]
    public void Only_a_fixed_variant_is_fixed_and_only_CITA6_is_FKort(
        string? variant,
        string? rateType,
        string? variableSubtype)
    {
        var loan = Assert.Single(LoansOf(Mortgage() with { LoanVariant = variant }));

        Assert.Equal(rateType, loan.RateType);
        Assert.Equal(variableSubtype, loan.VariableSubtype);
    }

    [Fact]
    public void The_refinancing_date_and_the_lender_are_passed_on()
    {
        var loan = Assert.Single(LoansOf(Mortgage() with
        {
            RefinanceDate = new DateOnly(2028, 1, 1),
            Lender = "Eksempel Realkredit",
        }));

        Assert.Equal(new DateOnly(2028, 1, 1), loan.RefinancingDate);
        Assert.Equal("Eksempel Realkredit", loan.Lender);
    }

    [Fact]
    public void The_lender_and_submitter_CVR_are_published_as_text_each_from_its_own_field()
    {
        var loan = Assert.Single(LoansOf(Mortgage() with { LenderVat = 21_832_278, RegistrationSubmitterVat = 64_806_815 }));

        Assert.Equal("21832278", loan.LenderCvr);
        Assert.Equal("64806815", loan.RegistrationSubmitterCvr);
    }

    [Theory]
    [InlineData(10_000_000, "10000000")]
    [InlineData(99_999_999, "99999999")]
    [InlineData(9_999_999, null)]
    [InlineData(100_000_000, null)]
    [InlineData(0, null)]
    [InlineData(-21_832_278, null)]
    [InlineData(null, null)]
    public void Only_a_number_of_eight_digits_is_a_CVR(int? vat, string? cvr)
    {
        var loan = Assert.Single(LoansOf(Mortgage() with { LenderVat = vat, RegistrationSubmitterVat = vat }));

        Assert.Equal(cvr, loan.LenderCvr);
        Assert.Equal(cvr, loan.RegistrationSubmitterCvr);
    }

    [Fact]
    public void A_fallback_reads_the_label_first_and_carries_only_the_address_and_the_slug()
    {
        var property = RaadtilboligMapper.ToFallbackProperty("udbyhojvej-10-8930-randers-no", "Udbyhøjvej 10, 8930 Randers NØ");

        Assert.NotNull(property);
        Assert.Equal(("Udbyhøjvej 10", 8930, "Randers NØ"), (property.Address, property.ZipCode, property.City));
        Assert.Equal(
            (null, null, null, null, null, null),
            (property.PropertyType, property.SquareMeters, property.EstimatedValue, property.EstimatedValueSignal,
                property.BbrNumber, property.Facts));
        Assert.Empty(property.RegisteredLoans);
        Assert.Equal("udbyhojvej-10-8930-randers-no", Provenance(property, EnrichedProperty.EnrichmentDataSlugKey));
        Assert.Single(property.EnrichmentData!);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("udbyhøjvej")]
    [InlineData("Udbyhøjvej 10, 0999 Randers NØ")]
    public void A_fallback_reads_the_slug_where_the_label_is_absent_or_no_address_the_contract_takes(string? label)
    {
        var property = RaadtilboligMapper.ToFallbackProperty("udbyhojvej-10-8930-randers-no", label);

        Assert.NotNull(property);
        Assert.Equal(("Udbyhojvej 10", 8930, "Randers NO"), (property.Address, property.ZipCode, property.City));
    }

    [Fact]
    public void A_fallback_reads_the_slug_where_the_label_is_longer_than_any_display_line_even_one_that_would_parse()
    {
        var padded = $"Udbyhøjvej 10,{new string(' ', 400)}8930 Randers NØ";

        var property = RaadtilboligMapper.ToFallbackProperty("udbyhojvej-10-8930-randers-no", padded);

        Assert.NotNull(property);
        Assert.Equal("Udbyhojvej 10", property.Address);
    }

    [Fact]
    public void A_fallback_with_neither_a_readable_label_nor_a_readable_slug_is_null() =>
        Assert.Null(RaadtilboligMapper.ToFallbackProperty("missing-property", "not an address"));

    private static IReadOnlyList<RegisteredLoan> LoansOf(HousingLoan loan) =>
        RaadtilboligMapper.ToEnrichedProperty(Njalsgade(), [loan]).RegisteredLoans;

    private static EnrichedProperty Enriched(HousingPropertyV3 property) => RaadtilboligMapper.ToEnrichedProperty(property, []);

    private static HousingLoan Mortgage() => new()
    {
        LoanType = LoanTypes.Mortgage,
        PrincipalBalance = 1_500_000m,
        InterestRatePercent = 4m,
        ContributionRatePercent = 0.5m,
        RemainingLoanTermYears = 25m,
    };

    private static HousingPropertyV3 Njalsgade() => new()
    {
        Address = "Njalsgade 21, 2300 København S",
        AddressSlug = "njalsgade-21-2300-kobenhavn-s",
        PropertyId = 100012345,
        PropertyType = "owner_apartment",
        WeightedArea = 92,
        PostalCode = "2300",
        City = "København S",
        PredictedTotalPurchaseSum = 3_850_000,
    };

    private static AutocompleteQueryV3 Row(string query, string slug) => new()
    {
        Query = query,
        Address = new AutoCompleteAddressV3 { Slug = slug },
    };

    private static string? Provenance(Core.Modules.Address.Enrichment.EnrichedProperty property, string key)
    {
        var blob = Assert.IsAssignableFrom<IReadOnlyDictionary<string, JsonElement>>(property.EnrichmentData);

        return blob[key].ValueKind == JsonValueKind.Null ? null : blob[key].GetString();
    }
}
