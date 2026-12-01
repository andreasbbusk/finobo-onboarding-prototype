using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;
using static FinoboPlatform.Calculator.Refinancing.Selection.LoanDecision;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing;

// The worked case René takes to a mortgage advisor: 3,000,000 entered by the customer in 8600, off the major-city
// list, so raised 8 % to 3,240,000 and lent on up to 2,592,000, at a 3.11 % benchmark.
public sealed class AdvisorCaseTests
{
    private static readonly PropertyInput Property = new(3_000_000m, ValueSource.UserInput, 8600);

    private static readonly ExistingLoan[] Loans =
    [
        new(LoanCategory.Mortgage, RateType.Variable, Repayment.Amortising, 3.8m, 24, 2_100_000m),
        new(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 6.5m, 10, 150_000m),
        new(LoanCategory.CarLoan, RateType.Fixed, Repayment.Amortising, 6m, 5, 100_000m),
        new(LoanCategory.CarLoan, RateType.Fixed, Repayment.Amortising, 6m, 7, 300_000m),
        new(LoanCategory.StudentLoan, RateType.Fixed, Repayment.Amortising, 2.6m, 10, 80_000m),
    ];

    private static RefinancingResult Result { get; } =
        new RefinancingCalculationBuilder(Property, Loans, TestMarkets.At(3.11m), TestZones.Approved)
            .Build()
            .Calculate();

    // All five would owe 2,730,000; leaving the bank loan costs the least saving, so 2,580,000 moves.
    [Fact]
    public void AdvisorCase_moves_all_but_the_bank_loan_which_does_not_fit_under_2_592_000()
    {
        var high = Result.Profile(RiskProfile.High);

        Assert.Equal((3_240_000m, 2_592_000m), (Result.Property.UpliftedValue, Result.Property.LendingLimit));
        Assert.Equal([Moved, DoesNotFit, Moved, Moved, Moved], high.Plan.Loans);
        Assert.Equal(2_580_000m, high.NewDebt);
    }

    // The staying bank loan's 150,000 is still on the property, so 3,240,000 less 2,730,000 is free, and 2,730,000
    // over 3,240,000 is the loan-to-value.
    [Fact]
    public void AdvisorCase_shows_19_903_today_8_390_new_saves_139_000_a_year_and_frees_510_000_at_0_8426_loan_to_value()
    {
        Assert.Equal(
            new RefinancingFigures
            {
                CurrentMonthlyPayment = 19_903,
                NewMonthlyPayment = 8_390,
                MonthlySavings = 11_513,
                YearlySavings = 139_000,
                DebtReduction = 0,
                FreeEquity = 510_000,
                LoanToValue = 0.8426m,
            },
            RefinancingFigures.Of(Result));
    }

    [Fact]
    public void AdvisorCase_values_each_loan_by_what_moving_it_saves() =>
        Assert.Equal(
            [5_683m, 1_314m, 1_674m, 3_605m, 550m],
            Result.Profile(RiskProfile.High).Loans.Select(loan => DisplayRounding.Nearest(loan.MonthlySavingIfMoved)));
}
