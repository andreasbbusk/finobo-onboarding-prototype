using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;
using static FinoboPlatform.Calculator.Refinancing.Selection.LoanDecision;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing;

// The default build's figures are pinned by SpecExampleTests; these pin what the builder adds to them.
public sealed class RefinancingCalculationBuilderTests
{
    private static readonly BondPrices LoanZeroAt90 = new(new Dictionary<int, decimal> { [0] = 90m });

    private static readonly SpecExample Example = SpecExample.One;

    [Fact]
    public void Refuses_a_case_with_no_loans() =>
        Assert.Throws<ArgumentException>(
            "loans",
            () => new RefinancingCalculationBuilder(Example.Property, [], SpecExample.Market, TestZones.Approved));

    [Fact]
    public void Refuses_a_null_loan() =>
        Assert.Throws<ArgumentException>(
            "loans",
            () => new RefinancingCalculationBuilder(
                Example.Property, [Example.Loans[0], null!], SpecExample.Market, TestZones.Approved));

    [Fact]
    public void Refuses_more_than_16_loans() =>
        Assert.Throws<ArgumentException>(
            "loans",
            () => new RefinancingCalculationBuilder(
                Example.Property, Loans(LargestSavingWithinLendingLimit.MaxLoans + 1), SpecExample.Market, TestZones.Approved));

    [Fact]
    public void Calculates_16_loans_with_the_default_selection() =>
        Assert.Equal(
            16,
            new RefinancingCalculationBuilder(Example.Property, Loans(16), SpecExample.Market, TestZones.Approved)
                .Build()
                .Calculate()
                .Profile(RiskProfile.High)
                .Plan.Loans.Count);

    [Fact]
    public void Refuses_null_zones() =>
        Assert.Throws<ArgumentNullException>(
            "zones",
            () => new RefinancingCalculationBuilder(Example.Property, Example.Loans, SpecExample.Market, null!));

    [Fact]
    public void A_second_debt_conversion_fails_the_build_not_the_call_and_names_the_step()
    {
        var builder = Example.Builder().WithBondPrices(LoanZeroAt90).WithBondPrices(LoanZeroAt90);

        var refusal = Assert.Throws<InvalidOperationException>(builder.Build);

        Assert.Contains(CompositionStep.DebtConversion, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_loan_selection_fails_the_build_and_names_the_step()
    {
        var builder = Example.Builder()
            .WithLoanSelection(new ScriptedLoanSelection(Moved, Moved, Moved))
            .WithLoanSelection(new ScriptedLoanSelection(Moved, Moved, Moved));

        var refusal = Assert.Throws<InvalidOperationException>(builder.Build);

        Assert.Contains(CompositionStep.LoanSelection, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_loan_selection_replaces_the_default_for_every_profile()
    {
        var calculation = Example.Builder().WithLoanSelection(new ScriptedLoanSelection(Moved, CheaperAsItIs, Moved)).Build();

        var result = calculation.Calculate();

        Assert.Equal(["ScriptedLoanSelection"], StrategiesOf(calculation, CompositionStep.LoanSelection));
        Assert.All(result.Profiles, profile => Assert.Equal([Moved, CheaperAsItIs, Moved], profile.Plan.Loans));
    }

    [Fact]
    public void A_second_profile_of_one_risk_fails_the_build_and_names_it()
    {
        var builder = Example.Builder().WithProfile(FiveYearHigh()).WithProfile(FiveYearHigh());

        var refusal = Assert.Throws<InvalidOperationException>(builder.Build);

        Assert.Contains("HighProfile", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Steps_set_once_each_combine_into_one_build()
    {
        var builder = Example.Builder()
            .WithBondPrices(LoanZeroAt90)
            .WithProfile(FiveYearHigh());

        Assert.Equal(
            ["BondPriceConversion", "FiveYearAnnuityProfile"],
            StrategiesOf(builder.Build(), CompositionStep.DebtConversion, "HighProfile"));
    }

    [Fact]
    public void Refuses_a_price_for_a_position_with_no_loan_at_the_call_while_the_last_loan_takes_one()
    {
        var builder = Example.Builder();

        builder.WithBondPrices(new BondPrices(new Dictionary<int, decimal> { [2] = 97m }));

        Assert.Throws<ArgumentOutOfRangeException>(
            "bondPrices",
            () => Example.Builder().WithBondPrices(new BondPrices(new Dictionary<int, decimal> { [3] = 97m })));
    }

    [Fact]
    public void Refuses_a_profile_whose_risk_names_no_member() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Example.Builder().WithProfile(new FiveYearAnnuityProfile((RiskProfile)7)));

    // Every loan is cheaper as it is than over 5 years, so the selection is scripted to move them all anyway.
    [Fact]
    public void A_custom_profile_replaces_the_default_of_its_risk_so_2_450_000_at_4_percent_over_5_years_pays_45_120()
    {
        var result = Example.Builder()
            .WithProfile(FiveYearHigh())
            .WithLoanSelection(new ScriptedLoanSelection(Moved, Moved, Moved))
            .Build()
            .Calculate();

        var high = result.Profile(RiskProfile.High);
        Assert.Equal(PaymentSchedule.Annuity(2_450_000m, 4m, 5), high.Schedule);
        Assert.Equal(45_120m, Rounding.Nearest(high.MonthlyPayment));
        Assert.Equal([RiskProfile.High], result.Profiles.Select(profile => profile.Risk));
    }

    // The low-risk profile keeps example 1's 400,000 interest-only mortgage, which costs 1,400 today and 1,909.66 moved.
    [Fact]
    public void A_fixed_annuity_profile_adds_a_low_risk_outcome_on_its_own_plan_so_example_1_borrows_2_050_000_and_pays_11_187()
    {
        var result = Example.Builder().WithProfile(new FixedAnnuityProfile(4m)).Build().Calculate();

        var low = result.Profile(RiskProfile.Low);
        Assert.Equal([RiskProfile.High, RiskProfile.Low], result.Profiles.Select(profile => profile.Risk));
        Assert.Equal((2_050_000m, 11_187m), (low.NewDebt, Rounding.Nearest(low.MonthlyPayment)));
        Assert.Equal(2_450_000m, result.Profile(RiskProfile.High).NewDebt);
    }

    [Fact]
    public void With_bond_prices_a_priced_loan_takes_its_price_and_an_unpriced_one_keeps_the_table()
    {
        ExistingLoan[] loans =
        [
            new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 5m, 25, 1_800_000m),
            new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 3m, 25, 1_000_000m),
        ];

        var result = new RefinancingCalculationBuilder(
                Example.Property, loans, TestMarkets.FivePointMarket, TestZones.Approved)
            .WithBondPrices(LoanZeroAt90)
            .Build()
            .Calculate();

        // 1,800,000 at its price of 90 and 1,000,000 at the table's 94; the sum at the table's 96.5 for 3.5 %.
        Assert.Equal([1_620_000m, 940_000m], result.Conversion.LoanDebts);
        Assert.Equal(2_470_400m, result.Profile(RiskProfile.High).NewDebt);
    }

    [Fact]
    public void The_default_composition_names_rules_version_1_and_each_steps_strategy_in_the_order_they_run()
    {
        var calculation = Example.Builder().Build();

        Assert.Equal("1", calculation.Composition.RulesVersion);
        Assert.Equal(
            [
                new CompositionStep("CurrentPayment", "ScheduledPayment"),
                new CompositionStep("DebtConversion", "BondBuybackConsolidation"),
                new CompositionStep("HighProfile", "InterestOnlyBenchmarkProfile"),
                new CompositionStep("LoanSelection", "LargestSavingWithinLendingLimit"),
            ],
            calculation.Composition.Steps);
    }

    [Fact]
    public void The_composition_cannot_be_changed_through_the_list_it_hands_out()
    {
        var calculation = Example.Builder().Build();

        Assert.Throws<NotSupportedException>(() => ((ICollection<CompositionStep>)calculation.Composition.Steps).Clear());
        Assert.Equal(4, calculation.Calculate().Composition.Steps.Count);
    }

    [Fact]
    public void The_result_echoes_the_composition_market_and_zones_and_has_no_sections_without_a_module()
    {
        var calculation = Example.Builder().WithBondPrices(LoanZeroAt90).Build();

        var result = calculation.Calculate();

        Assert.Same(calculation.Composition, result.Composition);
        Assert.Same(SpecExample.Market, result.Market);
        Assert.Same(TestZones.Approved, result.Zones);
        Assert.Equal(["BondPriceConversion"], StrategiesOf(calculation, CompositionStep.DebtConversion));
        Assert.Empty(result.Sections);
    }

    // Example 1's value entered by the customer, as only that is uplifted.
    [Fact]
    public void Prices_equity_with_the_zones_it_was_given_so_an_11_percent_major_city_frees_4_440_000_less_2_450_000()
    {
        var zones = new ZoneUplifts(11m, 8m, TestZones.Approved.MajorCityPostcodes);
        var property = new PropertyInput(4_000_000m, ValueSource.UserInput, 5000);

        var result = new RefinancingCalculationBuilder(property, Example.Loans, SpecExample.Market, zones)
            .Build()
            .Calculate();

        Assert.Equal(
            (PropertyZone.MajorCity, 11m, 1_990_000m),
            (result.Property.Zone, result.Property.UpliftPercent, result.Profile(RiskProfile.High).Equity.FreeEquity));
    }

    [Fact]
    public void A_built_calculation_ignores_later_changes_to_the_builder_and_to_the_loans_it_was_given()
    {
        var loans = new List<ExistingLoan>(Example.Loans);
        var builder = new RefinancingCalculationBuilder(Example.Property, loans, SpecExample.Market, TestZones.Approved);
        var calculation = builder.Build();

        loans.RemoveAt(0);
        builder.WithProfile(FiveYearHigh());

        var high = calculation.Calculate().Profile(RiskProfile.High);
        Assert.Equal((2_450_000m, 30), (high.NewDebt, high.Schedule.TotalYears));
    }

    private static FiveYearAnnuityProfile FiveYearHigh() => new(RiskProfile.High);

    // Each a small variable bank loan, which takes no room under the limit, so every set of them fits.
    private static ExistingLoan[] Loans(int count) =>
    [
        .. Enumerable.Range(1, count).Select(index =>
            new ExistingLoan(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 5m + index, 10, 10_000m * index)),
    ];

    private static string[] StrategiesOf(RefinancingCalculation calculation, params string[] steps) =>
        [.. steps.Select(step => calculation.Composition.Steps.Single(entry => entry.Step == step).Strategy)];
}
