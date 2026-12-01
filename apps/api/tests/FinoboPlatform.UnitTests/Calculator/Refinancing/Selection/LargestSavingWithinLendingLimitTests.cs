using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;
using static FinoboPlatform.Calculator.Refinancing.Selection.LoanDecision;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Selection;

// Rasmus' example: 2,400,000 lent on a value raised 8 % to 3,000,000, at a 3 % interest-only benchmark; car loan A
// (100,000 over 5 years) costs 1,933.28 and 250 moved, car loan B (300,000 over 7 years) 4,382.57 and 750 moved.
public sealed class LargestSavingWithinLendingLimitTests
{
    private static readonly ExistingLoan CarLoanA =
        new(LoanCategory.CarLoan, RateType.Fixed, Repayment.Amortising, 6m, 5, 100_000m);

    private static readonly ExistingLoan CarLoanB =
        new(LoanCategory.CarLoan, RateType.Fixed, Repayment.Amortising, 6m, 7, 300_000m);

    // A user-input value takes its zone's uplift, and 4672 is off the major-city list, so this comes to 3,000,000.
    private static readonly PropertyInput Property = new(3_000_000m / 1.08m, ValueSource.UserInput, 4672);

    private static readonly MarketAssumptions Market = TestMarkets.At(3m);

    [Fact]
    public void A_2_050_000_mortgage_leaves_350_000_of_room_so_car_loan_B_moves_and_A_does_not_fit()
    {
        var high = High(CheapMortgage(2_050_000m), CarLoanA, CarLoanB);

        Assert.Equal([CheaperAsItIs, DoesNotFit, Moved], high.Plan.Loans);
        Assert.Equal((350_000m, 300_000m, 3_633m), (high.Plan.Room, high.NewDebt, Shown(high.MonthlySavings)));
    }

    [Fact]
    public void A_2_200_000_mortgage_leaves_200_000_of_room_so_car_loan_A_moves_and_B_does_not_fit()
    {
        var high = High(CheapMortgage(2_200_000m), CarLoanA, CarLoanB);

        Assert.Equal([CheaperAsItIs, Moved, DoesNotFit], high.Plan.Loans);
        Assert.Equal((200_000m, 100_000m, 1_683m), (high.Plan.Room, high.NewDebt, Shown(high.MonthlySavings)));
    }

    [Fact]
    public void A_1_950_000_mortgage_leaves_450_000_of_room_so_both_car_loans_move()
    {
        var high = High(CheapMortgage(1_950_000m), CarLoanA, CarLoanB);

        Assert.Equal([CheaperAsItIs, Moved, Moved], high.Plan.Loans);
        Assert.Equal((450_000m, 400_000m, 5_316m), (high.Plan.Room, high.NewDebt, Shown(high.MonthlySavings)));
    }

    // The family loan costs nothing today and 125 moved; the 450,000 of room holds it beside both car loans.
    [Fact]
    public void A_loan_that_is_cheaper_as_it_is_stays_though_it_fits()
    {
        var familyLoan = new ExistingLoan(LoanCategory.FamilyLoan, RateType.Fixed, Repayment.InterestOnly, 0m, 10, 50_000m);

        var high = High(CheapMortgage(1_950_000m), CarLoanA, CarLoanB, familyLoan);

        Assert.Equal([CheaperAsItIs, Moved, Moved, CheaperAsItIs], high.Plan.Loans);
        Assert.Equal(400_000m, high.NewDebt);
    }

    // The 4 % mortgage would save money moved, but alone it is above the 2,400,000 limit and, staying, fills it.
    [Fact]
    public void A_mortgage_alone_above_the_limit_moves_nothing_so_the_saving_is_0_and_the_payment_todays()
    {
        var mortgage = new ExistingLoan(LoanCategory.Mortgage, RateType.Variable, Repayment.InterestOnly, 4m, 30, 2_600_000m);

        var result = Calculate(mortgage, CarLoanA, CarLoanB);
        var high = result.Profile(RiskProfile.High);

        Assert.Equal([DoesNotFit, DoesNotFit, DoesNotFit], high.Plan.Loans);
        Assert.Equal((0m, 0m, 0m), (high.Plan.Room, high.NewDebt, high.MonthlySavings));
        Assert.Equal(result.Current.MonthlyPayment, high.MonthlyPayment);
    }

    // Both save 250 a month moved: 100,000 at 6 % and 50,000 at 9 %, interest-only, against the 3 % benchmark.
    [Fact]
    public void Of_two_equal_savings_that_do_not_both_fit_the_one_with_less_debt_moves_wherever_it_is()
    {
        var larger = InterestOnlyCarLoan(6m, 100_000m);
        var smaller = InterestOnlyCarLoan(9m, 50_000m);

        var high = High(CheapMortgage(2_280_000m), larger, smaller);

        Assert.Equal([CheaperAsItIs, DoesNotFit, Moved], high.Plan.Loans);
    }

    // 100,000 at 6 % saves 250 moved, as do two of 50,000 at 6 % together, on the same 100,000 of debt.
    [Fact]
    public void Of_two_equal_savings_on_equal_debt_the_fewer_loans_move()
    {
        var half = InterestOnlyCarLoan(6m, 50_000m);

        var high = High(CheapMortgage(2_300_000m), half, half, InterestOnlyCarLoan(6m, 100_000m));

        Assert.Equal([CheaperAsItIs, DoesNotFit, DoesNotFit, Moved], high.Plan.Loans);
    }

    [Fact]
    public void Of_two_equal_loans_of_which_one_fits_the_earlier_moves()
    {
        var high = High(CheapMortgage(2_050_000m), CarLoanB, CarLoanB);

        Assert.Equal([CheaperAsItIs, Moved, DoesNotFit], high.Plan.Loans);
    }

    [Fact]
    public void A_moved_mortgage_counts_at_its_share_of_the_new_loan_so_2_500_000_bought_back_and_priced_at_94_fits()
    {
        var mortgage = new ExistingLoan(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 3m, 30, 2_500_000m);
        var market = TestMarkets.At(3m, TestMarkets.FivePointBondPrices);

        var high = new RefinancingCalculationBuilder(Property, [mortgage], market, TestZones.Approved)
            .Build()
            .Calculate()
            .Profile(RiskProfile.High);

        Assert.Equal([Moved], high.Plan.Loans);
        Assert.Equal(2_350_000m * 0.94m, high.NewDebt);
    }

    // Moving the 1 % mortgage, bought back at 80, would free the room the 10 % car loan needs, and the two together
    // would save 583.33 a month; a loan that is cheaper as it is stays all the same.
    [Fact]
    public void A_cheaper_mortgage_stays_though_moving_it_would_make_room_for_a_car_loan_that_saves()
    {
        var mortgage = new ExistingLoan(LoanCategory.Mortgage, RateType.Fixed, Repayment.InterestOnly, 1m, 30, 2_000_000m);
        var market = TestMarkets.At(3m, new BondPriceTable([new(1m, 80m), new(3m, 100m)]));

        var high = High(market, mortgage, InterestOnlyCarLoan(10m, 500_000m));

        Assert.Equal([CheaperAsItIs, DoesNotFit], high.Plan.Loans);
        Assert.Equal((0m, 0m), (high.NewDebt, high.MonthlySavings));
    }

    // At 105 the two would borrow 2,415,000, though their debts come to 2,300,000.
    [Fact]
    public void Prices_each_loan_at_its_share_of_the_new_loan_so_at_105_a_bank_and_a_car_loan_no_longer_both_fit()
    {
        var high = High(AtConsolidationPrice(105m), SevenPercentBankLoan(2_000_000m), CarLoanB);

        Assert.Equal([Moved, DoesNotFit], high.Plan.Loans);
        Assert.Equal(2_100_000m, high.NewDebt);
    }

    // At 102, 500,000 interest-only at 3.05 % costs 1,270.83 today and 1,275 as its 510,000 share of a 3 % loan.
    [Fact]
    public void Prices_each_loan_at_its_share_of_the_new_loan_so_at_102_a_loan_just_above_the_benchmark_stays()
    {
        var high = High(AtConsolidationPrice(102m), InterestOnlyCarLoan(3.05m, 500_000m), CarLoanB);

        Assert.Equal([CheaperAsItIs, Moved], high.Plan.Loans);
        Assert.Equal((306_000m, 3_618m), (high.NewDebt, Shown(high.MonthlySavings)));
    }

    // At 87.5 the two borrow 2,187,500, though their debts come to 2,500,000.
    [Fact]
    public void Prices_each_loan_at_its_share_of_the_new_loan_so_at_87_5_a_bank_and_a_car_loan_both_fit()
    {
        var high = High(AtConsolidationPrice(87.5m), SevenPercentBankLoan(2_200_000m), CarLoanB);

        Assert.Equal([Moved, Moved], high.Plan.Loans);
        Assert.Equal(2_187_500m, high.NewDebt);
    }

    [Fact]
    public void Refuses_more_loans_than_it_can_try_every_set_of() =>
        Assert.Throws<ArgumentException>(
            "loans",
            () => new LargestSavingWithinLendingLimit().Plan(
                [.. Enumerable.Repeat(new PricedLoan(CarLoanA, 100_000m, new LoanPosition(1_000m, 250m)), 17)],
                2_400_000m));

    // A 0.5 % interest-only mortgage is cheaper as it is in either profile, so it stays and takes its debt in room.
    private static ExistingLoan CheapMortgage(decimal debt) =>
        new(LoanCategory.Mortgage, RateType.Fixed, Repayment.InterestOnly, 0.5m, 30, debt);

    private static ExistingLoan InterestOnlyCarLoan(decimal ratePercent, decimal debt) =>
        new(LoanCategory.CarLoan, RateType.Fixed, Repayment.InterestOnly, ratePercent, 5, debt);

    private static ExistingLoan SevenPercentBankLoan(decimal debt) =>
        new(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 7m, 10, debt);

    // Only a fixed-rate mortgage is bought back, so a table of one price changes only the price of the moved sum.
    private static MarketAssumptions AtConsolidationPrice(decimal price) =>
        TestMarkets.At(3m, new BondPriceTable([new(3m, price)]));

    private static RefinancingResult Calculate(MarketAssumptions market, params ExistingLoan[] loans) =>
        new RefinancingCalculationBuilder(Property, loans, market, TestZones.Approved).Build().Calculate();

    private static RefinancingResult Calculate(params ExistingLoan[] loans) => Calculate(Market, loans);

    private static ProfileOutcome High(MarketAssumptions market, params ExistingLoan[] loans) =>
        Calculate(market, loans).Profile(RiskProfile.High);

    private static ProfileOutcome High(params ExistingLoan[] loans) => High(Market, loans);

    private static decimal Shown(decimal amount) => DisplayRounding.Nearest(amount);
}
