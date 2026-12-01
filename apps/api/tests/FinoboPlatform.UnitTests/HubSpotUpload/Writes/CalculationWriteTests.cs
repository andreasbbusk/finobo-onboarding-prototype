using System.Globalization;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.HubSpotUpload.Writes;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.Writes;

public sealed class CalculationWriteTests
{
    private static readonly OnboardingLoan Mortgage =
        new(Guid.Empty, LoanCategories.Mortgage, 1_800_000m, 4.5m, 25, null, null, null, null, null, null);

    private static readonly OnboardingLoan BankLoan =
        new(Guid.Empty, LoanCategories.BankLoan, 250_000m, 7.5m, 10, null, null, null, null, null, null);

    [Fact]
    public void A_calculation_without_loans_facts_or_goals_writes_the_property_the_result_the_household_and_the_conversion_point_and_nothing_else()
    {
        var write = CalculationWrite.From(Calculation(squareMeters: 92, propertyValue: 3_500_000.50m));

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["address"] = "Njalsgade 21",
                ["zip"] = "2300",
                ["city"] = "København S",
                ["company"] = "Njalsgade 21, 2300 København S",
                ["auto_boligtype__c"] = "Ejerlejlighed",
                ["kunde_boligtype__c"] = "Ejerlejlighed",
                ["auto_kvm_bolig__c"] = "92",
                ["kunde_kvm_bolig__c"] = "92",
                ["kunde_boligv_rdi__c"] = "3500000.5",
                ["resultat_bolig_vardi__c"] = "3500000.5",
                ["boligv_rdi__c"] = "3500000.5",
                ["boligv_rdi_ekstern__c"] = "3500000.5",
                ["friv_rdi_ekstern__c"] = "1550000",
                ["friv_rdi_bolig_1"] = "1550000",
                ["m_nedlig_besparelse_ekstern__c"] = "6723",
                ["arlig_besparelse_ekstern"] = "81000",
                ["resultat__potentiel_nedsk_ring_i_restg_l_2"] = "0",
                ["g_ld_i_boliglan"] = "Nej",
                ["beregner_personer_i_husstanden"] = "1",
                ["beregner_personer_i_husstanden_born"] = "0",
                ["konverteringspunkt__c"] = "Platform_Onboarding",
            },
            write.Properties);
        Assert.Equal("anna@example.dk", write.Email);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void An_unknown_area_or_type_is_left_out(int? squareMeters)
    {
        var write = CalculationWrite.From(Calculation(squareMeters, propertyValue: 3_500_000m, propertyType: null));

        Assert.DoesNotContain("auto_kvm_bolig__c", write.Properties.Keys);
        Assert.DoesNotContain("kunde_kvm_bolig__c", write.Properties.Keys);
        Assert.DoesNotContain("auto_boligtype__c", write.Properties.Keys);
        Assert.DoesNotContain("kunde_boligtype__c", write.Properties.Keys);
        Assert.Equal("3500000", write.Properties["kunde_boligv_rdi__c"]);
    }

    [Fact]
    public void A_blank_address_leaves_out_the_address_and_the_company()
    {
        var write = CalculationWrite.From(Calculation(squareMeters: 92, propertyValue: 3_500_000m, address: " "));

        Assert.DoesNotContain("address", write.Properties.Keys);
        Assert.DoesNotContain("company", write.Properties.Keys);
        Assert.Equal("2300", write.Properties["zip"]);
    }

    [Fact]
    public void The_providers_facts_are_written_as_numbers_and_midnight_utc_dates()
    {
        var write = CalculationWrite.From(Calculation(squareMeters: 92, propertyValue: 3_500_000m, facts: Facts(2_150_000m)));

        Assert.Equal("2150000", write.Properties["auto_seneste_vurderingsbel_b__c"]);
        Assert.Equal("2150000", write.Properties["boligv_rdi__c"]);
        Assert.Equal("2150000", write.Properties["boligv_rdi_ekstern__c"]);
        Assert.Equal("1577836800000", write.Properties["auto_seneste_vurderingsdato__c"]);
        Assert.Equal("1552608000000", write.Properties["auto_senest_handel__c"]);
        Assert.Equal("-1073001600000", write.Properties["auto_opf_rsels_r__c"]);
        Assert.Equal("3500000", write.Properties["kunde_boligv_rdi__c"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Without_a_public_valuation_the_property_value_falls_back_to_the_calculations(int? valuation)
    {
        var facts = Facts(valuation) with { PublicValuationYear = null, LastPurchaseDate = null, ConstructionYear = null };

        var write = CalculationWrite.From(Calculation(squareMeters: 92, propertyValue: 3_500_000m, facts: facts));

        Assert.Equal("3500000", write.Properties["boligv_rdi__c"]);
        Assert.Equal("3500000", write.Properties["boligv_rdi_ekstern__c"]);
        Assert.Empty(write.Properties.Keys.Intersect(
            ["auto_seneste_vurderingsbel_b__c", "auto_seneste_vurderingsdato__c", "auto_senest_handel__c", "auto_opf_rsels_r__c"]));
    }

    private static PropertyFacts Facts(decimal? publicValuation) =>
        new()
        {
            PublicValuation = publicValuation,
            PublicValuationYear = 2020,
            LastPurchaseDate = new DateOnly(2019, 3, 15),
            ConstructionYear = 1936,
        };

    [Fact]
    public void A_zero_equity_or_debt_is_left_out_while_a_zero_saving_or_rate_is_sent()
    {
        var calculation = Calculation(squareMeters: 92, propertyValue: 3_500_000m) with
        {
            Loans = [Mortgage with { InterestRate = 0m, RemainingDebt = 0m, MonthlyPayment = 10_000m }],
            Figures = SpecExampleFigures.One with { FreeEquity = 0m, MonthlySavings = 0m, YearlySavings = 0m },
        };

        var properties = CalculationWrite.From(calculation).Properties;

        Assert.DoesNotContain("friv_rdi_ekstern__c", properties.Keys);
        Assert.DoesNotContain("friv_rdi_bolig_1", properties.Keys);
        Assert.DoesNotContain("boligg_ld_ekstern__c", properties.Keys);
        Assert.DoesNotContain("kunde_restg_ld__c", properties.Keys);
        Assert.Equal(
            ("0", "0", "0", "0"),
            (properties["m_nedlig_besparelse_ekstern__c"],
                properties["arlig_besparelse_ekstern"],
                properties["realkreditl_n_rente_ekstern__c"],
                properties["kunde_rentesats__c"]));
    }

    [Theory]
    [InlineData(LoanCategories.Mortgage, "0.045")]
    [InlineData(LoanCategories.BankLoan, "0.075")]
    public void The_primary_loan_is_the_first_mortgage_or_else_the_first_loan(string secondCategory, string primaryRate)
    {
        var properties = PropertiesOf(BankLoan, Mortgage with { Category = secondCategory });

        Assert.Equal(primaryRate, properties["realkreditl_n_rente_ekstern__c"]);
        Assert.Equal(primaryRate, properties["kunde_rentesats__c"]);
    }

    // The options are the values measured on the sandbox's rentetype selects, which refuse any other.
    [Theory]
    [InlineData(LoanRateTypes.Fixed, "Fast")]
    [InlineData(LoanRateTypes.Variable, "Variabel")]
    [InlineData(null, null)]
    public void The_primary_loans_rate_type_is_its_rentetype_option_or_left_out(string? rateType, string? option)
    {
        var properties = PropertiesOf(Mortgage with { RateType = rateType });

        Assert.Equal(
            (option, option, option),
            (properties.GetValueOrDefault("realkreditl_n_type_ekstern__c"),
                properties.GetValueOrDefault("auto_rentetype__c"),
                properties.GetValueOrDefault("kunde_rentetype__c")));
    }

    // One exact map rather than spot checks, so a stray key HubSpot would refuse fails here too.
    [Fact]
    public void A_mortgage_takes_the_slot_of_its_place_among_the_mortgages_and_the_bank_loans_fill_boliglan_then_banklan_1()
    {
        var calculation = Calculation(squareMeters: null, propertyValue: 0m, propertyType: null, address: " ") with
        {
            Loans =
            [
                BankLoan with { RateType = LoanRateTypes.Fixed, Repayment = LoanRepayments.InterestOnly, Note = "Køkken", MonthlyPayment = 1_563m },
                Mortgage with { RateType = LoanRateTypes.Fixed, RefinancingDate = new DateOnly(2027, 1, 1), Note = "Første", MonthlyPayment = 10_523m },
                BankLoan with { RemainingDebt = 100_000m, InterestRate = 6m, MonthlyPayment = 1_110m },
                Mortgage with
                {
                    RemainingDebt = 400_000m, InterestRate = 4.2m, RemainingTermYears = 20, RateType = LoanRateTypes.Variable,
                    Repayment = LoanRepayments.InterestOnly, VariableSubtype = LoanVariableSubtypes.FKort, Note = "Sidste",
                    MonthlyPayment = 1_400m,
                },
            ],
        };

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["zip"] = "2300",
                ["city"] = "København S",
                ["friv_rdi_ekstern__c"] = "1550000",
                ["friv_rdi_bolig_1"] = "1550000",
                ["boligg_ld_ekstern__c"] = "2550000",
                ["kunde_restg_ld__c"] = "2550000",
                ["m_nedlig_besparelse_ekstern__c"] = "6723",
                ["arlig_besparelse_ekstern"] = "81000",
                ["resultat__potentiel_nedsk_ring_i_restg_l_2"] = "0",
                ["realkreditl_n_type_ekstern__c"] = "Fast",
                ["auto_rentetype__c"] = "Fast",
                ["kunde_rentetype__c"] = "Fast",
                ["realkreditl_n_rente_ekstern__c"] = "0.045",
                ["kunde_rentesats__c"] = "0.045",
                ["realkreditl_n_l_betid_r_ekstern__c"] = "25",
                ["kunde_l_betid__c"] = "25",
                ["antal_g_ld_i_realkredit_bolig_1"] = "2",
                ["g_ld_i_realkredit_1"] = "1800000",
                ["realkredit_rente_bolig_1__lan_1"] = "0.045",
                ["realkredit_lbetid_bolig_1_lan_1"] = "25",
                ["realkredit_ydelse__pr_mdr__bolig_1__lan_1"] = "10523",
                ["realkredit_med_uden_afdrag__bolig_1__lan_1"] = "Med afdrag",
                ["realkredit_lanetype_lan_1_bolig_1"] = "Fastforrentet",
                ["refinansieringsdato_bolig_1__lan_1"] = "1798761600000",
                ["g_ld_i_realkredit_2"] = "400000",
                ["realkredit_rente_bolig_1__lan_2"] = "0.042",
                ["realkredit_lbetid_bolig_1_lan_2"] = "20",
                ["realkredit_ydelse__pr_mdr__bolig_1__lan_2"] = "1400",
                ["realkredit_med_uden_afdrag__bolig_1__lan_2"] = "Uden afdrag",
                ["realkredit_lanetype_lan_2_bolig_1"] = "Variabel",
                ["realkredit_variabel_rente_bolig_1__lan_2"] = "F-kort",
                ["note_til_realkreditlan"] = "Sidste",
                ["g_ld_i_boliglan"] = "Ja",
                ["antal_banklan"] = "1",
                ["boliglan_storrelse"] = "250000",
                ["boliglan_rente"] = "0.075",
                ["boliglan_lbetid"] = "10",
                ["boliglan_ydelse__pr_mdr_"] = "1563",
                ["boliglan_meduden_afdrag"] = "Uden afdrag",
                ["boliglan_lanetype"] = "Fastforrentet",
                ["note_til_boliglan"] = "Køkken",
                ["banklan_1_storrelse"] = "100000",
                ["banklan_1_rente"] = "0.06",
                ["banklan_1_ydelse__pr_mdr_"] = "1110",
                ["beregner_personer_i_husstanden"] = "1",
                ["beregner_personer_i_husstanden_born"] = "0",
                ["konverteringspunkt__c"] = "Platform_Onboarding",
            },
            CalculationWrite.From(calculation).Properties);
    }

    [Theory]
    [InlineData("4.5", "0.045")]
    [InlineData("4.125", "0.04125")]
    public void Every_rate_is_sent_as_a_fraction(string percent, string fraction)
    {
        var rate = decimal.Parse(percent, CultureInfo.InvariantCulture);
        var mortgage = Mortgage with { InterestRate = rate };
        var bankLoan = BankLoan with { InterestRate = rate };
        string[] rateProperties =
        [
            "kunde_rentesats__c", "realkreditl_n_rente_ekstern__c", "realkredit_rente_bolig_1__lan_1",
            "realkredit_rente_bolig_1__lan_2", "realkredit_rente_bolig_1__lan_3", "boliglan_rente", "banklan_1_rente",
        ];

        var properties = PropertiesOf(mortgage, mortgage, mortgage, bankLoan, bankLoan);

        Assert.All(rateProperties, name => Assert.Equal(fraction, properties[name]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void The_mortgage_count_is_a_measured_option_and_fills_as_many_slots(int count)
    {
        var properties = PropertiesOf([.. Enumerable.Repeat(Mortgage, count)]);

        Assert.Equal(count.ToString(CultureInfo.InvariantCulture), properties["antal_g_ld_i_realkredit_bolig_1"]);
        Assert.Contains($"g_ld_i_realkredit_{count}", properties.Keys);
        Assert.DoesNotContain($"g_ld_i_realkredit_{count + 1}", properties.Keys);
    }

    [Theory]
    [InlineData(LoanCategories.CarLoan, "antal_billan", "beregner_billan")]
    [InlineData(LoanCategories.ConsumerLoan, "antal_forbrugslan", "beregner_forbrugslan")]
    [InlineData(LoanCategories.StudentLoan, "antal_sulan", "beregner_su_lan")]
    [InlineData(LoanCategories.FamilyLoan, "antal_tillgslan__familielan", "beregner_tillaegslan")]
    public void A_car_consumer_student_or_family_loan_is_counted_and_takes_the_slot_of_its_place_among_its_kind(
        string category,
        string countProperty,
        string slotPrefix)
    {
        var loan = BankLoan with { Category = category };
        var calculation = Calculation(squareMeters: null, propertyValue: 0m) with
        {
            Loans =
            [
                loan with { MonthlyPayment = 1_563m },
                BankLoan with { MonthlyPayment = 1_800m },
                loan with { RemainingDebt = 100_000m, InterestRate = 6m, MonthlyPayment = 1_110m },
            ],
        };

        Assert.Equal(
            new Dictionary<string, string>
            {
                [countProperty] = "2",
                [$"{slotPrefix}_1_storrelse"] = "250000",
                [$"{slotPrefix}_1_rente"] = "0.075",
                [$"{slotPrefix}_1_ydelse__pr_mdr_"] = "1563",
                [$"{slotPrefix}_2_storrelse"] = "100000",
                [$"{slotPrefix}_2_rente"] = "0.06",
                [$"{slotPrefix}_2_ydelse__pr_mdr_"] = "1110",
            },
            CountsAndSlots(CalculationWrite.From(calculation).Properties));
    }

    [Fact]
    public void One_car_loan_sends_a_count_of_1_and_one_slot_and_nothing_for_the_kinds_the_customer_does_not_have()
    {
        var properties = PropertiesOf(BankLoan with { Category = LoanCategories.CarLoan });

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["antal_billan"] = "1",
                ["beregner_billan_1_storrelse"] = "250000",
                ["beregner_billan_1_rente"] = "0.075",
                ["beregner_billan_1_ydelse__pr_mdr_"] = "10000",
            },
            CountsAndSlots(properties));
    }

    [Fact]
    public void A_car_loan_after_a_consumer_loan_takes_the_slot_of_its_place_among_the_car_loans()
    {
        var carLoan = BankLoan with { Category = LoanCategories.CarLoan };

        var properties = PropertiesOf(
            carLoan,
            BankLoan with { Category = LoanCategories.ConsumerLoan },
            carLoan with { RemainingDebt = 100_000m, InterestRate = 6m });

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["antal_billan"] = "2",
                ["beregner_billan_1_storrelse"] = "250000",
                ["beregner_billan_1_rente"] = "0.075",
                ["beregner_billan_1_ydelse__pr_mdr_"] = "10000",
                ["beregner_billan_2_storrelse"] = "100000",
                ["beregner_billan_2_rente"] = "0.06",
                ["beregner_billan_2_ydelse__pr_mdr_"] = "10000",
                ["antal_forbrugslan"] = "1",
                ["beregner_forbrugslan_1_storrelse"] = "250000",
                ["beregner_forbrugslan_1_rente"] = "0.075",
                ["beregner_forbrugslan_1_ydelse__pr_mdr_"] = "10000",
            },
            CountsAndSlots(properties));
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(2, "1")]
    public void A_bank_loan_sets_g_ld_i_boliglan_and_antal_banklan_counts_only_the_bank_loans_after_the_boliglan(
        int bankLoanCount,
        string? count)
    {
        var properties = PropertiesOf([.. Enumerable.Repeat(BankLoan, bankLoanCount)]);

        Assert.Equal("Ja", properties["g_ld_i_boliglan"]);
        Assert.Equal(count, properties.GetValueOrDefault("antal_banklan"));
    }

    [Theory]
    [InlineData(LoanCategories.CarLoan)]
    [InlineData(LoanCategories.ConsumerLoan)]
    [InlineData(LoanCategories.StudentLoan)]
    [InlineData(LoanCategories.FamilyLoan)]
    public void A_car_consumer_student_or_family_loan_that_comes_first_is_the_primary_loan_only_without_a_mortgage(string category)
    {
        var firstLoan = BankLoan with { Category = category };

        Assert.Equal("0.045", PropertiesOf(firstLoan, Mortgage)["kunde_rentesats__c"]);
        Assert.Equal("0.075", PropertiesOf(firstLoan, BankLoan with { InterestRate = 4.5m })["kunde_rentesats__c"]);
    }

    // 0 years is a stated payment that repays the loan in under half a year, and null one that never repays it.
    [Theory]
    [InlineData(5, "5")]
    [InlineData(0, "0")]
    [InlineData(null, null)]
    public void A_primary_car_loan_sends_the_term_derived_from_its_payment_and_none_where_it_never_repays(int? years, string? term)
    {
        var properties = PropertiesOf(BankLoan with { Category = LoanCategories.CarLoan, RemainingTermYears = years });

        Assert.Equal(term, properties.GetValueOrDefault("kunde_l_betid__c"));
        Assert.Equal(term, properties.GetValueOrDefault("realkreditl_n_l_betid_r_ekstern__c"));
    }

    /// <summary>The <c>antal_</c> and <c>beregner_</c> properties among <paramref name="properties"/>.</summary>
    private static Dictionary<string, string> CountsAndSlots(IReadOnlyDictionary<string, string> properties) =>
        properties
            .Where(property => property.Key.StartsWith("antal_", StringComparison.Ordinal)
                || property.Key.StartsWith("beregner_", StringComparison.Ordinal))
            .Where(property => !property.Key.StartsWith("beregner_personer_i_husstanden", StringComparison.Ordinal))
            .ToDictionary();

    [Theory]
    [InlineData(LoanVariableSubtypes.FKort, "F-kort", null)]
    [InlineData(LoanVariableSubtypes.F1, "F1", null)]
    [InlineData(LoanVariableSubtypes.F3, "F3", null)]
    [InlineData(LoanVariableSubtypes.F5, "F5", null)]
    [InlineData(LoanVariableSubtypes.RenteMax, "Rentemax", null)]
    [InlineData(LoanVariableSubtypes.Other, "Andet", null)]
    [InlineData(LoanVariableSubtypes.F2, "Andet", "F2")]
    [InlineData(LoanVariableSubtypes.F4, "Andet", "F4")]
    [InlineData(LoanVariableSubtypes.F10, "Andet", "F10")]
    [InlineData(LoanVariableSubtypes.FlexT, "Andet", "FLEX_T")]
    [InlineData(LoanVariableSubtypes.FlexLife, "Andet", "FLEX_LIFE")]
    public void A_variable_subtype_writes_its_measured_option_and_one_without_an_option_names_itself(
        string subtype,
        string option,
        string? otherText)
    {
        var properties = PropertiesOf(Mortgage with { VariableSubtype = subtype });

        Assert.Equal(option, properties["realkredit_variabel_rente_bolig_1__lan_1"]);
        Assert.Equal(otherText, properties.GetValueOrDefault("realkredit_anden_variabel_rente_type_bolig_1__lan_1"));
        Assert.Equal(otherText, properties.GetValueOrDefault("anden_lanetype_bolig_1__lan_1"));
    }

    [Fact]
    public void The_callers_own_words_for_a_variable_rate_fill_both_text_properties()
    {
        var properties = PropertiesOf(
            Mortgage with { VariableSubtype = LoanVariableSubtypes.Other, OtherVariableRateType = "Kort rente" });

        Assert.Equal("Andet", properties["realkredit_variabel_rente_bolig_1__lan_1"]);
        Assert.Equal("Kort rente", properties["realkredit_anden_variabel_rente_type_bolig_1__lan_1"]);
        Assert.Equal("Kort rente", properties["anden_lanetype_bolig_1__lan_1"]);
    }

    [Theory]
    [InlineData(LoanRateTypes.Fixed, "Fastforrentet", "Fastforrentet")]
    [InlineData(LoanRateTypes.Variable, "Variabel", "Variabel")]
    [InlineData(null, "Andet", null)]
    public void A_rate_type_writes_its_measured_option_and_none_is_andet_on_a_mortgage_only(
        string? rateType,
        string mortgageOption,
        string? homeLoanOption)
    {
        var properties = PropertiesOf(Mortgage with { RateType = rateType }, BankLoan with { RateType = rateType });

        Assert.Equal(mortgageOption, properties["realkredit_lanetype_lan_1_bolig_1"]);
        Assert.Equal(homeLoanOption, properties.GetValueOrDefault("boliglan_lanetype"));
    }

    [Theory]
    [InlineData(LoanRepayments.Amortising, "Med afdrag")]
    [InlineData(LoanRepayments.InterestOnly, "Uden afdrag")]
    [InlineData(null, "Med afdrag")]
    public void A_repayment_writes_its_measured_option_and_none_reads_as_amortising(string? repayment, string option)
    {
        var properties = PropertiesOf(Mortgage with { Repayment = repayment }, BankLoan with { Repayment = repayment });

        Assert.Equal(option, properties["realkredit_med_uden_afdrag__bolig_1__lan_1"]);
        Assert.Equal(option, properties["boliglan_meduden_afdrag"]);
    }

    // A car loan requires its payment, so its 0 is an answer where a home loan's 0 reads as unknown.
    [Fact]
    public void A_rate_and_a_car_loans_payment_of_0_are_written_and_a_debt_or_home_loan_payment_of_0_is_left_out()
    {
        var mortgage = Mortgage with { RemainingDebt = 0m, InterestRate = 0m, MonthlyPayment = 0m };
        var bankLoan = mortgage with { Category = LoanCategories.BankLoan };
        var carLoan = mortgage with { Category = LoanCategories.CarLoan };
        var calculation = Calculation(squareMeters: null, propertyValue: 0m) with { Loans = [mortgage, bankLoan, bankLoan, carLoan] };

        var properties = CalculationWrite.From(calculation).Properties;

        Assert.Equal(
            ("0", "0", "0", "0", "0"),
            (properties["realkredit_rente_bolig_1__lan_1"],
                properties["boliglan_rente"],
                properties["banklan_1_rente"],
                properties["beregner_billan_1_rente"],
                properties["beregner_billan_1_ydelse__pr_mdr_"]));
        Assert.DoesNotContain(
            properties.Keys,
            key => key is "g_ld_i_realkredit_1" or "realkredit_ydelse__pr_mdr__bolig_1__lan_1"
                or "boliglan_storrelse" or "boliglan_ydelse__pr_mdr_"
                or "banklan_1_storrelse" or "banklan_1_ydelse__pr_mdr_"
                or "beregner_billan_1_storrelse");
    }

    [Theory]
    [InlineData(GoalKind.Renovation, "Renovere bolig")]
    [InlineData(GoalKind.Investing, "Opsparing og investering")]
    [InlineData(GoalKind.Room, "Få mere luft i økonomien")]
    [InlineData(GoalKind.Purchase, "Større køb, fx en bil")]
    [InlineData(GoalKind.Overview, "Overblik over min økonomi")]
    [InlineData(GoalKind.Move, "Flytte eller købe bolig")]
    public void Each_kind_but_other_writes_its_formal_kategorier_option_and_no_text(GoalKind kind, string option)
    {
        var properties = PropertiesOf(new OnboardingGoal(kind, null));

        Assert.Equal(option, properties["formal_kategorier"]);
        Assert.DoesNotContain("beregner_formaal_med_forloebet", properties.Keys);
    }

    [Fact]
    public void Several_goals_join_their_options_with_semicolons_in_the_requests_order()
    {
        var properties = PropertiesOf(new OnboardingGoal(GoalKind.Room, null), new OnboardingGoal(GoalKind.Renovation, null));

        Assert.Equal("Få mere luft i økonomien;Renovere bolig", properties["formal_kategorier"]);
    }

    [Fact]
    public void The_other_goals_words_go_to_beregner_formaal_med_forloebet_only()
    {
        var properties = PropertiesOf(new OnboardingGoal(GoalKind.Other, " Ny carport "));

        Assert.Equal("Ny carport", properties["beregner_formaal_med_forloebet"]);
        Assert.DoesNotContain("formal_kategorier", properties.Keys);
    }

    [Fact]
    public void Other_between_two_goals_adds_no_separator_and_gives_its_own_words()
    {
        var properties = PropertiesOf(
            new OnboardingGoal(GoalKind.Room, null),
            new OnboardingGoal(GoalKind.Other, "Ny carport"),
            new OnboardingGoal(GoalKind.Move, null));

        Assert.Equal("Få mere luft i økonomien;Flytte eller købe bolig", properties["formal_kategorier"]);
        Assert.Equal("Ny carport", properties["beregner_formaal_med_forloebet"]);
    }

    // The selects' options as read on both portals; HubSpot refuses the whole write over any other value.
    [Fact]
    public void Every_household_size_the_request_allows_is_written_as_one_of_the_selects_options()
    {
        var adultValues = Enumerable.Range(1, HouseholdFieldRules.MaxHouseholdAdults)
            .Select(adults => HouseholdOf(adults, children: 0)["beregner_personer_i_husstanden"]);
        var childValues = Enumerable.Range(0, HouseholdFieldRules.MaxChildren + 1)
            .Select(children => HouseholdOf(adults: 2, children)["beregner_personer_i_husstanden_born"]);

        Assert.Equal(["1", "2"], adultValues);
        Assert.Equal(["0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10"], childValues);
    }

    [Fact]
    public void The_bank_is_written_as_given_and_the_expenses_as_a_number()
    {
        var properties = PropertiesOf(new HouseholdEconomy("Sparekassen Sjælland-Fyn", 12_500.50m, null, null));

        Assert.Equal("Sparekassen Sjælland-Fyn", properties["beregner_voksen_1_nuvaerende_bank"]);
        Assert.Equal("12500.5", properties["beregner_indbetaler_til_faste_udgifter"]);
    }

    [Fact]
    public void Expenses_of_0_are_written_and_a_bank_not_given_is_left_out()
    {
        var properties = PropertiesOf(HouseholdEconomy.None with { FixedMonthlyExpenses = 0m });

        Assert.Equal("0", properties["beregner_indbetaler_til_faste_udgifter"]);
        Assert.DoesNotContain("beregner_voksen_1_nuvaerende_bank", properties.Keys);
    }

    [Fact]
    public void Each_salary_given_is_written_before_and_after_tax_and_0_is_an_answer()
    {
        var properties = PropertiesOf(HouseholdEconomy.None with
        {
            FirstAdultSalary = new MonthlySalary(35_000m, 23_439m),
            SecondAdultSalary = new MonthlySalary(0m, 0m),
        });

        Assert.Equal("35000", properties["beregner_voksen_1_lon_for_skat"]);
        Assert.Equal("23439", properties["beregner_voksen_1_lon_efter_skat"]);
        Assert.Equal("0", properties["beregner_voksen_2_lon_for_skat"]);
        Assert.Equal("0", properties["beregner_voksen_2_lon_efter_skat"]);
    }

    [Fact]
    public void A_salary_not_given_is_left_out()
    {
        var properties = PropertiesOf(HouseholdEconomy.None with { FirstAdultSalary = new MonthlySalary(35_000m, 23_439m) });

        Assert.DoesNotContain("beregner_voksen_2_lon_for_skat", properties.Keys);
        Assert.DoesNotContain("beregner_voksen_2_lon_efter_skat", properties.Keys);
    }

    private static IReadOnlyDictionary<string, string> PropertiesOf(HouseholdEconomy economy) =>
        CalculationWrite.From(Calculation(squareMeters: null, propertyValue: 0m) with { Economy = economy }).Properties;

    private static IReadOnlyDictionary<string, string> HouseholdOf(int adults, int children) =>
        CalculationWrite.From(Calculation(squareMeters: null, propertyValue: 0m) with { Adults = adults, Children = children })
            .Properties;

    /// <summary>The write's properties for <paramref name="goals"/>, without loans.</summary>
    private static IReadOnlyDictionary<string, string> PropertiesOf(params OnboardingGoal[] goals) =>
        CalculationWrite.From(Calculation(squareMeters: null, propertyValue: 0m) with { Goals = goals }).Properties;

    /// <summary>The write's properties for <paramref name="loans"/>, each costing 10,000 a month.</summary>
    private static IReadOnlyDictionary<string, string> PropertiesOf(params OnboardingLoan[] loans) =>
        CalculationWrite.From(
            Calculation(squareMeters: null, propertyValue: 0m) with
            {
                Loans = [.. loans.Select(loan => loan with { MonthlyPayment = 10_000m })],
            }).Properties;

    private static CalculationSubmission Calculation(
        int? squareMeters,
        decimal propertyValue,
        string? propertyType = "Ejerlejlighed",
        string address = " Njalsgade 21 ",
        PropertyFacts? facts = null) =>
        new()
        {
            Email = " Anna@Example.DK",
            Property = new EnrichedProperty
            {
                Address = address,
                ZipCode = 2300,
                City = "København S",
                PropertyType = propertyType,
                SquareMeters = squareMeters,
                EstimatedValue = null,
                BbrNumber = null,
                Facts = facts,
                RegisteredLoans = [],
            },
            PropertyValue = propertyValue,
            Loans = [],
            Figures = SpecExampleFigures.One,
            Goals = [],
            Adults = 1,
            Children = 0,
            Economy = HouseholdEconomy.None,
        };
}
