using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;
using static FinoboPlatform.Calculator.Refinancing.Selection.LoanDecision;

namespace FinoboPlatform.UnitTests.Modules.Calculators;

public sealed class LoanCountsTests
{
    public static TheoryData<LoanDecision[], int> Plans => new()
    {
        { [CheaperAsItIs, DoesNotFit, CheaperAsItIs], 3 },
        { [Moved, Moved, Moved], 1 },
        { [Moved, DoesNotFit, Moved], 2 },
        { [Moved], 1 },
    };

    [Theory]
    [MemberData(nameof(Plans))]
    public void Counts_every_loan_before_and_after_the_loans_that_stay_plus_one_new_loan_only_when_any_moves(
        LoanDecision[] decisions,
        int newLoanCount) =>
        Assert.Equal(new LoanCounts(decisions.Length, newLoanCount), LoanCounts.Of(new LoanPlan(decisions, Room: 0m)));

    // At a 3 % interest-only benchmark the mortgage and the student loan cost less as they are, and the car and the
    // consumer loan, 340,000 together, fit in the 350,000 the mortgage leaves under the 2,400,000 limit.
    [Fact]
    public void Counts_every_category_today_and_the_two_staying_loans_plus_the_new_one_after_two_unsecured_loans_move()
    {
        ExistingLoan[] loans =
        [
            new(LoanCategory.Mortgage, RateType.Fixed, Repayment.InterestOnly, 0.5m, 30, 2_050_000m),
            new(LoanCategory.CarLoan, RateType.Fixed, Repayment.Amortising, 6m, 7, 300_000m),
            new(LoanCategory.ConsumerLoan, RateType.Variable, Repayment.Amortising, 12m, 5, 40_000m),
            new(LoanCategory.StudentLoan, RateType.Fixed, Repayment.InterestOnly, 1m, 10, 50_000m),
        ];

        var result = new RefinancingCalculationBuilder(
                new PropertyInput(3_000_000m, ValueSource.Avm, 6800), loans, TestMarkets.At(3m), TestZones.Approved)
            .Build()
            .Calculate();

        Assert.Equal([CheaperAsItIs, Moved, Moved, CheaperAsItIs], result.Profile(RiskProfile.High).Plan.Loans);
        Assert.Equal(new LoanCounts(Current: 4, New: 3), LoanCounts.Of(result));
    }
}
