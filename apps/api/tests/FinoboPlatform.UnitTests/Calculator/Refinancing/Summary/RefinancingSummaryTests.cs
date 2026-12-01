using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Summary;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Summary;

// The headline figures are pinned by SpecExampleTests; these pin the rounding behind them and the breakdown.
public sealed class RefinancingSummaryTests
{
    private static readonly PropertyInput Property = new(900_000m, ValueSource.PublicValuation, 4672);

    // 480 interest-only costs 2 a month at 5 % and 1.60 at 4 %.
    [Fact]
    public void Shows_a_saving_of_0_40_a_month_as_0_a_month_and_0_a_year_not_1000()
    {
        var shown = RefinancingSummary.Of(Calculate(InterestOnlyAtFivePercent(480m), TestMarkets.At(4m)))
            .Profile(RiskProfile.High);

        Assert.Equal((0m, 0m), (shown.MonthlySavings, shown.YearlySavings));
    }

    // 100,080 interest-only costs 417 a month at 5 % and 333.60 at 4 %; twelve unrounded months would be 1,000.80.
    [Fact]
    public void Takes_the_yearly_saving_from_the_shown_monthly_one_so_83_40_a_month_shows_83_and_1000_a_year_not_2000()
    {
        var shown = RefinancingSummary.Of(Calculate(InterestOnlyAtFivePercent(100_080m), TestMarkets.At(4m)))
            .Profile(RiskProfile.High);

        Assert.Equal((83m, 1_000m), (shown.MonthlySavings, shown.YearlySavings));
    }

    // 1,200 interest-only costs 5 a month at 5 % and 4 at 4 %.
    [Fact]
    public void Rounds_a_saving_of_1_krone_a_month_up_so_it_shows_1000_a_year_not_0()
    {
        var shown = RefinancingSummary.Of(Calculate(InterestOnlyAtFivePercent(1_200m), TestMarkets.At(4m)))
            .Profile(RiskProfile.High);

        Assert.Equal((1m, 1_000m), (shown.MonthlySavings, shown.YearlySavings));
    }

    [Fact]
    public void Rounds_twelve_shown_months_up_to_the_whole_thousand_so_example_1s_80_676_shows_81_000()
    {
        var shown = RefinancingSummary.Of(SpecExample.One.Builder().Build().Calculate()).Profile(RiskProfile.High);

        Assert.Equal((6_723m, 81_000m), (shown.MonthlySavings, shown.YearlySavings));
    }

    // Rounded along the way, the new debt would be 1,000,001 and the free equity shown 999,999.
    [Fact]
    public void Rounds_only_when_shown_so_2_000_000_20_less_1_000_000_60_of_debt_shows_1_000_000_free()
    {
        var property = new PropertyInput(2_000_000.20m, ValueSource.Avm, 6800);
        ExistingLoan[] loans =
            [new(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 4m, 20, 1_000_000.60m)];

        var result = new RefinancingCalculationBuilder(property, loans, SpecExample.Market, TestZones.Approved)
            .Build()
            .Calculate();

        var high = result.Profile(RiskProfile.High);
        Assert.Equal((1_000_000.60m, 999_999.60m), (high.NewDebt, high.Equity.FreeEquity));
        Assert.Equal(1_000_000m, RefinancingSummary.Of(result).Profile(RiskProfile.High).FreeEquity);
    }

    // Example 1's value entered by the customer in 5000 is raised 13 % to 4,520,000.
    [Fact]
    public void Shows_the_loan_to_value_over_the_uplifted_value_to_4_decimals_so_2_450_000_over_4_520_000_shows_0_5420()
    {
        var userInputExample = SpecExample.One with { Property = new(4_000_000m, ValueSource.UserInput, 5000) };

        var shown = RefinancingSummary.Of(userInputExample.Builder().Build().Calculate()).Profile(RiskProfile.High);

        Assert.Equal((2_070_000m, 0.542m), (shown.FreeEquity, shown.LoanToValue));
    }

    // 468,000 at 2 % is bought back at 96.33…, and decimal stores 450,840 a hair low, so its 5 % costs
    // 1,878.4999… a month: shown as 1,879.
    [Fact]
    public void Shows_each_loans_payments_in_whole_kroner_so_2368_today_against_1879()
    {
        var result = Calculate(BoughtBackAt96(), BoughtBackMarket());

        var high = result.Profile(RiskProfile.High);
        var row = RefinancingSummary.Of(result).Profile(RiskProfile.High).Loans[0];
        Assert.Equal(1_878.4999999999999999999999999m, high.Loans[0].NewMonthlyPayment);
        Assert.Equal(new LoanSummary(2_368m, 1_879m), row);
    }

    // The same loan's 450,840 converted debt is shown whole, though decimal stores it a hair low.
    [Fact]
    public void Shows_each_loans_converted_debt_in_whole_kroner_so_468_000_bought_back_at_96_33_shows_450_840()
    {
        var result = Calculate(BoughtBackAt96(), BoughtBackMarket());

        Assert.True(result.Conversion.LoanDebts[0] < 450_840m);
        Assert.Equal([450_840m], RefinancingSummary.Of(result).ConvertedLoanDebts);
    }

    // Example 1's loans interest-only at the 4 % benchmark: 6,000, 1,333.33 and 833.33.
    [Fact]
    public void Breaks_the_profile_down_by_loan_so_example_1_shows_6000_1333_and_833()
    {
        var summary = RefinancingSummary.Of(SpecExample.One.Builder().Build().Calculate());

        var high = summary.Profile(RiskProfile.High);
        Assert.Equal([6_000m, 1_333m, 833m], high.Loans.Select(loan => loan.NewMonthlyPayment));
        Assert.Equal([10_523m, 1_400m, 2_968m], high.Loans.Select(loan => loan.CurrentMonthlyPayment));
    }

    private static ExistingLoan[] InterestOnlyAtFivePercent(decimal debt) =>
        [new(LoanCategory.Mortgage, RateType.Variable, Repayment.InterestOnly, 5m, 30, debt)];

    private static ExistingLoan[] BoughtBackAt96() =>
        [new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 2m, 20, 468_000m)];

    private static MarketAssumptions BoughtBackMarket() =>
        TestMarkets.At(5m, new BondPriceTable([new(1m, 95m), new(2.5m, 97m), new(4m, 99m), new(5m, 100m)]));

    private static RefinancingResult Calculate(ExistingLoan[] loans, MarketAssumptions market) =>
        new RefinancingCalculationBuilder(Property, loans, market, TestZones.Approved).Build().Calculate();
}
