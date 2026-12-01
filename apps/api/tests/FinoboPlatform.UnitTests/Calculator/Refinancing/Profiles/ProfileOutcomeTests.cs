using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing.Conversion;
using FinoboPlatform.Calculator.Refinancing.Current;
using FinoboPlatform.Calculator.Refinancing.Equity;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Profiles.Interfaces;
using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.Calculator.Refinancing.Selection.Interfaces;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;
using static FinoboPlatform.Calculator.Refinancing.Selection.LoanDecision;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Profiles;

// The plans here are scripted, so each test pins what the profile makes of a plan rather than how one is chosen.
public sealed class ProfileOutcomeTests
{
    private static readonly InterestOnlyBenchmarkProfile High = new();

    // 1,200,000 interest-only at 6 % costs 6,000 a month today, and 600,000 at 20 % costs 10,000.
    private static readonly ExistingLoan SixThousandMortgage =
        new(LoanCategory.Mortgage, RateType.Variable, Repayment.InterestOnly, 6m, 30, 1_200_000m);

    private static readonly ExistingLoan TenThousandBankLoan =
        new(LoanCategory.BankLoan, RateType.Variable, Repayment.InterestOnly, 20m, 30, 600_000m);

    private static readonly PropertyPosition Property = new(3_000_000m, PropertyZone.Unknown, 8m, 3_240_000m, 2_592_000m);

    private static readonly MarketAssumptions AtZeroPercent = TestMarkets.At(0m);

    private static readonly MarketAssumptions AtFourPercent = TestMarkets.At(4m);

    // At 0 % the new loan pays nothing for 10 years, then 1,200,000 / 240 = 5,000 a month.
    [Fact]
    public void Saves_todays_payment_less_the_new_one_so_6000_against_0_saves_6000_a_month()
    {
        var outcome = Outcome(new ScriptedLoanSelection(Moved), AtZeroPercent, SixThousandMortgage);

        Assert.Equal((0m, 6_000m), (outcome.MonthlyPayment, outcome.MonthlySavings));
    }

    [Fact]
    public void Takes_its_risk_and_schedule_from_the_profile_on_the_moved_debt()
    {
        var outcome = Outcome(new ScriptedLoanSelection(Moved), AtZeroPercent, SixThousandMortgage);

        Assert.Equal(
            (RiskProfile.High, new PaymentSchedule(1_200_000m, 0m, 30, 10), 1_200_000m),
            (outcome.Risk, outcome.Schedule, outcome.NewDebt));
    }

    [Fact]
    public void Saves_nothing_rather_than_a_negative_amount_when_the_new_loan_costs_more()
    {
        var oneThousandToday = new ExistingLoan(LoanCategory.Mortgage, RateType.Variable, Repayment.InterestOnly, 1m, 30, 1_200_000m);

        var outcome = Outcome(new ScriptedLoanSelection(Moved), TestMarkets.At(6m), oneThousandToday);

        Assert.Equal((6_000m, 0m), (outcome.MonthlyPayment, outcome.MonthlySavings));
    }

    // 2,000,000 interest-only at 5 % costs 8,333.33 today, and 2,040,000 at 4.95 % costs 8,415: no saving
    // is guaranteed, so a rate above the benchmark adds nothing to the 0, and a dearer principal reduces no debt.
    [Fact]
    public void Saves_0_and_reduces_no_debt_when_the_bought_back_debt_makes_the_new_loan_dearer()
    {
        ExistingLoan[] loans = [new(LoanCategory.Mortgage, RateType.Fixed, Repayment.InterestOnly, 5m, 30, 2_000_000m)];
        var conversion = DebtConversionOutcome.Consolidated(loans, [102m], 100m);

        var outcome = Outcome(new ScriptedLoanSelection(Moved), TestMarkets.At(4.95m), loans, conversion);

        Assert.Equal((8_415m, 0m, 0m), (outcome.MonthlyPayment, outcome.MonthlySavings, outcome.DebtReduction));
    }

    [Fact]
    public void Prices_each_converted_debt_by_the_profiles_rule_in_input_order_so_1_200_000_and_600_000_at_4_percent_pay_4000_and_2000()
    {
        var loans = Outcome(new ScriptedLoanSelection(Moved, Moved), AtFourPercent, SixThousandMortgage, TenThousandBankLoan).Loans;

        Assert.Equal([6_000m, 10_000m], loans.Select(loan => loan.CurrentMonthlyPayment));
        Assert.Equal([4_000m, 2_000m], loans.Select(loan => loan.NewMonthlyPayment));
    }

    [Fact]
    public void Prices_each_converted_debt_by_a_low_risk_profiles_annuity_so_1_200_000_and_600_000_at_0_percent_pay_over_360_months()
    {
        var loans = Outcome(
                new FixedAnnuityProfile(0m),
                new ScriptedLoanSelection(Moved, Moved),
                AtFourPercent,
                [SixThousandMortgage, TenThousandBankLoan])
            .Loans;

        Assert.Equal([1_200_000m / 360m, 600_000m / 360m], loans.Select(loan => loan.NewMonthlyPayment));
    }

    [Fact]
    public void Adds_what_the_staying_loans_cost_today_so_4000_new_beside_10_000_staying_pays_14_000_and_saves_2000()
    {
        var outcome = Outcome(new ScriptedLoanSelection(Moved, CheaperAsItIs), AtFourPercent, SixThousandMortgage, TenThousandBankLoan);

        Assert.Equal(
            (1_200_000m, 10_000m, 14_000m, 2_000m),
            (outcome.NewDebt, outcome.StayingMonthlyPayment, outcome.MonthlyPayment, outcome.MonthlySavings));
    }

    [Fact]
    public void Moving_nothing_borrows_nothing_pays_todays_16_000_saves_0_and_frees_the_value_less_both_loans_on_it()
    {
        var outcome = Outcome(new ScriptedLoanSelection(CheaperAsItIs, DoesNotFit), AtFourPercent, SixThousandMortgage, TenThousandBankLoan);

        Assert.Equal(
            (0m, 16_000m, 0m, 0m, 1_440_000m),
            (outcome.NewDebt, outcome.MonthlyPayment, outcome.MonthlySavings, outcome.DebtReduction, outcome.Equity.FreeEquity));
    }

    // The staying bank loan's 600,000 is no part of what the new principal is set against.
    [Fact]
    public void Reduces_debt_by_what_the_moved_loans_owe_less_the_new_principal_so_1_200_000_bought_back_at_98_reduces_24_000()
    {
        ExistingLoan[] loans = [SixThousandMortgage, TenThousandBankLoan];
        var conversion = DebtConversionOutcome.Consolidated(loans, [98m, 100m], 100m);

        var outcome = Outcome(new ScriptedLoanSelection(Moved, CheaperAsItIs), AtFourPercent, loans, conversion);

        Assert.Equal((1_176_000m, 24_000m), (outcome.NewDebt, outcome.DebtReduction));
    }

    [Fact]
    public void Frees_the_value_less_the_new_debt_and_only_the_staying_debt_on_the_property_so_a_staying_car_loan_counts_for_nothing()
    {
        var carLoan = new ExistingLoan(LoanCategory.CarLoan, RateType.Fixed, Repayment.Amortising, 6m, 7, 300_000m);
        var bankLoan = new ExistingLoan(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 7m, 10, 400_000m);

        var outcome = Outcome(
            new ScriptedLoanSelection(Moved, CheaperAsItIs, CheaperAsItIs), AtFourPercent, SixThousandMortgage, carLoan, bankLoan);

        Assert.Equal(3_240_000m - 1_200_000m - 400_000m, outcome.Equity.FreeEquity);
    }

    [Fact]
    public void Asks_the_selection_about_each_loan_with_its_converted_debt_and_prices_and_the_propertys_limit()
    {
        ExistingLoan[] loans = [SixThousandMortgage, TenThousandBankLoan];
        var selection = new ScriptedLoanSelection(Moved, Moved);

        _ = Outcome(selection, AtFourPercent, loans, DebtConversionOutcome.Consolidated(loans, [98m, 100m], 100m));

        Assert.Equal(2_592_000m, selection.AskedLendingLimit);
        Assert.Equal(
            [
                new PricedLoan(SixThousandMortgage, 1_176_000m, new LoanPosition(6_000m, 3_920m)),
                new PricedLoan(TenThousandBankLoan, 600_000m, new LoanPosition(10_000m, 2_000m)),
            ],
            selection.AskedLoans);
    }

    // 1,200,000 and 600,000 at a consolidation price of 96 add 1,152,000 and 576,000 to the new loan.
    [Fact]
    public void Prices_each_loan_at_its_share_of_the_new_loan_so_1_200_000_at_96_pays_3840_and_saves_2160()
    {
        ExistingLoan[] loans = [SixThousandMortgage, TenThousandBankLoan];
        var selection = new ScriptedLoanSelection(Moved, CheaperAsItIs);

        var outcome = Outcome(selection, AtFourPercent, loans, DebtConversionOutcome.Consolidated(loans, [100m, 100m], 96m));

        Assert.Equal([1_152_000m, 576_000m], selection.AskedLoans.Select(loan => loan.NewDebtShare));
        Assert.Equal((1_152_000m, 3_840m, 2_160m), (outcome.NewDebt, outcome.Loans[0].NewMonthlyPayment, outcome.MonthlySavings));
        Assert.Equal(outcome.MonthlySavings, outcome.Loans[0].MonthlySavingIfMoved);
    }

    [Fact]
    public void Sets_each_of_example_1s_loans_against_the_benchmark_so_they_pay_6000_1333_and_833_and_save_6723_in_all()
    {
        var outcome = Outcome(High, new LargestSavingWithinLendingLimit(), SpecExample.Market, [.. SpecExample.One.Loans]);

        Assert.Equal([6_000m, 1_333m, 833m], outcome.Loans.Select(loan => loan.ShownNewMonthlyPayment));
        Assert.Equal(6_723m, DisplayRounding.Nearest(outcome.MonthlySavings));
    }

    [Fact]
    public void Refuses_a_plan_that_does_not_decide_every_loan() =>
        Assert.Throws<ArgumentException>(
            "selection",
            () => Outcome(new ScriptedLoanSelection(Moved), AtFourPercent, SixThousandMortgage, TenThousandBankLoan));

    [Fact]
    public void Refuses_a_conversion_that_does_not_hold_one_debt_per_loan()
    {
        ExistingLoan[] loans = [SixThousandMortgage, TenThousandBankLoan];
        var oneDebt = new DebtConversionOutcome([100m], [1_200_000m], 100m);

        Assert.Throws<ArgumentException>(
            "basis",
            () => Outcome(new ScriptedLoanSelection(Moved, Moved), AtFourPercent, loans, oneDebt));
    }

    private static ProfileOutcome Outcome(ILoanSelection selection, MarketAssumptions market, params ExistingLoan[] loans) =>
        Outcome(High, selection, market, loans);

    private static ProfileOutcome Outcome(
        ILoanProfile profile,
        ILoanSelection selection,
        MarketAssumptions market,
        ExistingLoan[] loans) =>
        Outcome(profile, selection, market, loans, DebtConversionOutcome.Consolidated(loans, [.. loans.Select(_ => 100m)], 100m));

    private static ProfileOutcome Outcome(
        ILoanSelection selection,
        MarketAssumptions market,
        ExistingLoan[] loans,
        DebtConversionOutcome conversion) =>
        Outcome(High, selection, market, loans, conversion);

    private static ProfileOutcome Outcome(
        ILoanProfile profile,
        ILoanSelection selection,
        MarketAssumptions market,
        ExistingLoan[] loans,
        DebtConversionOutcome conversion)
    {
        var basis = new ProfileBasis(loans, CurrentPosition.Of(loans, new ScheduledPayment()), conversion, Property, market);

        return ProfileOutcome.Of(profile, selection, basis);
    }
}
