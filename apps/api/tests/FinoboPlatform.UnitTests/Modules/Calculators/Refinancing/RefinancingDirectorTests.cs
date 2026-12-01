using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Conversion;
using FinoboPlatform.Calculator.Refinancing.Current;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;
using static FinoboPlatform.Core.Modules.Calculators.Refinancing.NotCalculableReason;

namespace FinoboPlatform.UnitTests.Modules.Calculators.Refinancing;

/// <summary>The Director at the edge: the recipe it runs for each set of answers, and what it refuses.</summary>
public sealed class RefinancingDirectorTests
{
    private static readonly RefinancingRequest ExampleOne = SpecExample.One.Request();

    private static readonly StatedLoan[] ExampleOneLoans = [.. ExampleOne.Loans];

    private static readonly RefinancingRequest ExampleTwo = SpecExample.Two.Request();

    private static readonly CompositionStep[] BaseSteps =
    [
        new(CompositionStep.CurrentPayment, nameof(ScheduledPayment)),
        new(CompositionStep.DebtConversion, nameof(BondBuybackConsolidation)),
        new(CompositionStep.Profile(RiskProfile.High), nameof(InterestOnlyBenchmarkProfile)),
        new(CompositionStep.LoanSelection, nameof(LargestSavingWithinLendingLimit)),
    ];

    // One row per recipe. A later module adds a row whose request carries its answer, with the steps it swaps or adds.
    private static readonly Dictionary<string, (RefinancingRequest Request, CompositionStep[] Steps)> RecipeRows = new()
    {
        ["base only"] = (ExampleOne, BaseSteps),
    };

    private static readonly Dictionary<string, (RefinancingRequest Request, NotCalculableReason Reason)> RefusalRows =
        new()
        {
            ["no property value"] = (WithValuation(null), NoPropertyValue),
            ["neither value nor postcode"] = (ExampleOne with { Property = new(Valuation: null, Postcode: null) }, NoPropertyValue),
            ["a negative property value"] = (WithValuation(new(-0.01m, ValueSource.Avm)), PropertyValueOutOfRange),
            ["an undefined value source"] = (WithValuation(new(4_000_000m, (ValueSource)7)), ValueSourceUndefined),
            ["no postcode"] = (WithPostcode(null), NoPostcode),
            ["postcode 999"] = (WithPostcode(999), PostcodeOutOfRange),
            ["postcode 10000"] = (WithPostcode(10_000), PostcodeOutOfRange),
            ["no loans"] = (ExampleOne with { Loans = [] }, NoLoans),
            ["17 loans"] = (WithBankLoans(LargestSavingWithinLendingLimit.MaxLoans + 1), TooManyLoans),
            ["a loan with no rate"] = (WithSecondLoan(ExampleOneLoans[1] with { RatePercent = null }), LoanRateMissing),
            ["a rate above 100 %"] = (WithSecondLoan(ExampleOneLoans[1] with { RatePercent = 100.01m }), LoanRateOutOfRange),
            ["a term of 51 years"] = (WithSecondLoan(ExampleOneLoans[1] with { RemainingTermYears = 51 }), LoanTermOutOfRange),
            ["a negative term"] = (WithSecondLoan(ExampleOneLoans[1] with { RemainingTermYears = -1 }), LoanTermOutOfRange),
            ["a negative debt"] = (WithSecondLoan(ExampleOneLoans[1] with { RemainingDebt = -0.01m }), LoanDebtOutOfRange),
        };

    private static readonly Dictionary<string, (RefinancingRequest Request, decimal PricedValue, decimal TotalDebt)>
        AskedValueRows = new()
        {
            ["example 1's public valuation of 4,000,000 in 5000, taken as it is"] =
                (ExampleOne, 4_000_000m, 2_450_000m),
            ["example 2's AVM of 2,500,000, taken as it is"] = (ExampleTwo, 2_500_000m, 1_500_000m),
            ["example 2's value as a last sale, taken as it is"] =
                (ExampleTwoAs(ValueSource.LastSale), 2_500_000m, 1_500_000m),
            ["example 2's value entered by the customer in 6800, raised 8 %"] =
                (ExampleTwoAs(ValueSource.UserInput), 2_700_000m, 1_500_000m),
        };

    // Each is null! past the compiler, which is the only way a caller can send one.
    private static readonly Dictionary<string, RefinancingRequest> NullPartRows = new()
    {
        ["a null loan"] = ExampleOne with { Loans = [ExampleOneLoans[0], null!] },
        ["a null property"] = ExampleOne with { Property = null! },
    };

    public static TheoryData<string> Recipes => [.. RecipeRows.Keys];

    public static TheoryData<string> Examples => [.. SpecExample.All.Select(example => example.Name)];

    public static TheoryData<string> NullParts => [.. NullPartRows.Keys];

    public static TheoryData<string> Refusals => [.. RefusalRows.Keys];

    public static TheoryData<string> AskedValues => [.. AskedValueRows.Keys];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Recipes))]
    public async Task Each_recipe_runs_exactly_its_steps(string recipe)
    {
        var (request, steps) = RecipeRows[recipe];

        var calculated = await CalculatedAsync(request);

        Assert.Equal(steps, calculated.Result.Composition.Steps);
        Assert.Empty(calculated.Result.Sections);
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public async Task Each_spec_example_stated_in_wire_spellings_shows_its_figures_exactly(string name)
    {
        var example = SpecExample.Named(name);

        var calculated = await CalculatedAsync(example.Request());

        Assert.Equal(example.Figures, RefinancingFigures.Of(calculated.Result));
    }

    [Fact]
    public async Task Calculates_with_the_market_its_source_supplies_asking_once()
    {
        var market = new MarketAssumptions(
            3.5m, TestMarkets.LendingLimitPercent, TestMarkets.NoBondPrices, MarketSource.Raadtilbolig);
        var source = new ScriptedMarketAssumptionsSource(market);

        var outcome = await Director(source).CalculateAsync(ExampleOne, Cancellation);

        Assert.Same(market, Assert.IsType<RefinancingOutcome.Calculated>(outcome).Result.Market);
        Assert.Equal(1, source.Calls);
    }

    [Theory]
    [MemberData(nameof(AskedValues))]
    public async Task Asks_the_market_about_the_value_after_any_uplift_and_the_loans_total_debt(string row)
    {
        var (request, pricedValue, totalDebt) = AskedValueRows[row];
        var source = new ScriptedMarketAssumptionsSource(SpecExample.Market);

        await Director(source).CalculateAsync(request, Cancellation);

        Assert.Equal((pricedValue, totalDebt), source.Asked);
    }

    [Fact]
    public async Task Calculates_with_the_zones_it_was_given_so_an_11_percent_major_city_frees_1_990_000()
    {
        var zones = new ZoneUplifts(11m, 8m, TestZones.Approved.MajorCityPostcodes);
        var director = new RefinancingDirector(new ScriptedMarketAssumptionsSource(SpecExample.Market), zones);

        var outcome = await director.CalculateAsync(EnteredByTheCustomer(5000), Cancellation);

        Assert.Equal(1_990_000m, RefinancingFigures.Of(Assert.IsType<RefinancingOutcome.Calculated>(outcome).Result).FreeEquity);
    }

    [Fact]
    public async Task Puts_a_postcode_off_the_list_in_the_unknown_zone_at_8_percent()
    {
        var calculated = await CalculatedAsync(EnteredByTheCustomer(6800));

        Assert.Equal((PropertyZone.Unknown, 8m), (calculated.Result.Property.Zone, calculated.Result.Property.UpliftPercent));
    }

    [Fact]
    public async Task Reports_the_defaults_it_applied_and_a_bank_loan_with_no_rate_type_still_gives_example_1s_figures()
    {
        var bankLoanWithNoRateType = ExampleOneLoans[2] with { RateType = null };

        var calculated = await CalculatedAsync(
            ExampleOne with { Loans = [ExampleOneLoans[0], ExampleOneLoans[1], bankLoanWithNoRateType] });

        Assert.Equal([new AppliedDefault(2, LoanField.RateType, DefaultCause.Missing)], calculated.AppliedDefaults);
        Assert.Equal(SpecExample.One.Figures, RefinancingFigures.Of(calculated.Result));
    }

    // 0 % fixed loans exist, so a stated 0 is a rate like any other, not a missing one.
    [Fact]
    public async Task A_stated_rate_of_0_percent_calculates_so_400_000_interest_only_at_0_costs_nothing_today()
    {
        var calculated = await CalculatedAsync(WithSecondLoan(ExampleOneLoans[1] with { RatePercent = 0m }));

        Assert.Equal(0m, calculated.Loans[1].RatePercent);
        Assert.Equal(0m, calculated.Result.Current.LoanMonthlyPayments[1]);
        Assert.Empty(calculated.AppliedDefaults);
    }

    [Fact]
    public async Task A_property_value_of_0_is_calculated_since_the_engine_takes_it() =>
        Assert.Equal(0m, RefinancingFigures.Of((await CalculatedAsync(WithValuation(new(0m, ValueSource.Avm)))).Result).FreeEquity);

    [Fact]
    public async Task Calculates_16_loans_the_most_the_engine_takes()
    {
        var calculated = await CalculatedAsync(WithBankLoans(LargestSavingWithinLendingLimit.MaxLoans));

        Assert.Equal(16, calculated.Result.Profile(RiskProfile.High).Plan.Loans.Count);
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task Refuses_base_data_the_engine_would_refuse_with_its_reason_and_asks_no_market(string refusal)
    {
        var (request, reason) = RefusalRows[refusal];
        var source = new ScriptedMarketAssumptionsSource(SpecExample.Market);

        var outcome = await Director(source).CalculateAsync(request, Cancellation);

        Assert.Equal(new RefinancingOutcome.NotCalculable(reason), outcome);
        Assert.Equal(0, source.Calls);
    }

    [Theory]
    [MemberData(nameof(NullParts))]
    public async Task Refuses_a_null_part_as_the_callers_defect_not_as_base_data(string part)
    {
        var director = Director(new ScriptedMarketAssumptionsSource(SpecExample.Market));

        await Assert.ThrowsAsync<ArgumentNullException>(
            "request",
            () => director.CalculateAsync(NullPartRows[part], Cancellation));
    }

    [Fact]
    public async Task Keeps_the_engine_input_it_calculated_from_so_the_run_can_be_recomputed()
    {
        var calculated = await CalculatedAsync(ExampleOne);

        Assert.Equal(SpecExample.One.Property, calculated.Property);
        Assert.Equal(SpecExample.One.Loans, calculated.Loans);
    }

    private static RefinancingDirector Director(ScriptedMarketAssumptionsSource source) =>
        new RefinancingDirector(source, TestZones.Approved);

    private static async Task<RefinancingOutcome.Calculated> CalculatedAsync(RefinancingRequest request)
    {
        var director = Director(new ScriptedMarketAssumptionsSource(SpecExample.Market));

        return Assert.IsType<RefinancingOutcome.Calculated>(await director.CalculateAsync(request, Cancellation));
    }

    private static RefinancingRequest WithValuation(CalculatorValuation? valuation) =>
        ExampleOne with { Property = ExampleOne.Property with { Valuation = valuation } };

    // Example 1's 4,000,000 as the customer entered it, the one source that takes the zone's uplift.
    private static RefinancingRequest EnteredByTheCustomer(int postcode) =>
        ExampleOne with { Property = new(new CalculatorValuation(4_000_000m, ValueSource.UserInput), postcode) };

    private static RefinancingRequest ExampleTwoAs(ValueSource source) =>
        ExampleTwo with { Property = new(new CalculatorValuation(2_500_000m, source), 6800) };

    // Example 1's 250,000 bank loan, stated the given number of times.
    private static RefinancingRequest WithBankLoans(int count) =>
        ExampleOne with { Loans = [.. Enumerable.Repeat(ExampleOneLoans[2], count)] };

    private static RefinancingRequest WithPostcode(int? postcode) =>
        ExampleOne with { Property = ExampleOne.Property with { Postcode = postcode } };

    // The second of three, so a refusal is shown to come from any loan, not just the first.
    private static RefinancingRequest WithSecondLoan(StatedLoan loan) =>
        ExampleOne with { Loans = [ExampleOneLoans[0], loan, ExampleOneLoans[2]] };
}
