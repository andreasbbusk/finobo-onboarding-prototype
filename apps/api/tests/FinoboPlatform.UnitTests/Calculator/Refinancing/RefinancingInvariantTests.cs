using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Calculator.Refinancing.Selection;
using FinoboPlatform.Calculator.Refinancing.Summary;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing;

// Each invariant holds on every case of a fixed grid: rate × term × debt × category and rate type × repayment,
// as runs of 1 to 4 loans, in three markets and on two properties.
public sealed class RefinancingInvariantTests
{
    // The last market prices a 7.5 % fixed mortgage above par twice, so its new loan costs more than
    // today's while the benchmark is still below today's rate.
    private static readonly MarketAssumptions[] Markets =
    [
        TestMarkets.At(4m),
        TestMarkets.FivePointMarket,
        TestMarkets.At(7.4m, TestMarkets.FivePointBondPrices),
    ];

    private static readonly PropertyInput[] Properties =
    [
        new(3_000_000m, ValueSource.UserInput, 5000),
        new(1_000_000m, ValueSource.UserInput, 4672),
    ];

    // One category for each way the categories treat a loan, which LoanCategoryFactsTests pins for every category.
    private static readonly LoanCategory[] Categories = [LoanCategory.Mortgage, LoanCategory.BankLoan, LoanCategory.CarLoan];

    private static readonly ExistingLoan[] Loans =
    [
        .. from ratePercent in new[] { 0m, 3m, 7.5m }
           from termYears in new[] { 1, 30 }
           from debt in new[] { 0m, 400_000m, 2_500_000m }
           from category in Categories
           from rateType in Enum.GetValues<RateType>()
           from repayment in Enum.GetValues<Repayment>()
           select new ExistingLoan(category, rateType, repayment, ratePercent, termYears, debt),
    ];

    private static readonly GridCase[] Grid =
    [
        .. from count in Enumerable.Range(1, 4)
           from start in Enumerable.Range(0, Loans.Length)
           from market in Markets
           from property in Properties
           select new GridCase([.. Enumerable.Range(start, count).Select(index => Loans[index % Loans.Length])], market, property),
    ];

    // No saving is guaranteed: where the new loan costs more, the saving is 0 and nothing is added to it.
    [Fact]
    public void Every_saving_is_todays_payment_less_the_new_one_or_0_where_the_new_one_costs_more()
    {
        var results = Grid.Select(gridCase => gridCase.Calculate()).ToList();
        var profiles = results
            .SelectMany(result => result.Profiles.Select(profile => (Today: result.Current.MonthlyPayment, Profile: profile)))
            .ToList();

        Assert.All(profiles, pair => Assert.Equal(
            decimal.Max(0m, pair.Today - pair.Profile.MonthlyPayment),
            pair.Profile.MonthlySavings));
        Assert.Contains(profiles, pair => pair.Profile.MonthlySavings == 0m && pair.Today > 0m);
    }

    [Fact]
    public void Every_yearly_saving_shown_is_the_whole_thousand_at_or_above_twelve_times_the_monthly_one_shown() =>
        Assert.All(Grid, gridCase => Assert.All(RefinancingSummary.Of(gridCase.Calculate()).Profiles, shown =>
        {
            Assert.Equal(0m, shown.YearlySavings % 1_000m);
            Assert.InRange(shown.YearlySavings - (shown.MonthlySavings * MonthlyRate.MonthsPerYear), 0m, 999m);
        }));

    [Fact]
    public void Free_equity_is_never_negative()
    {
        var profiles = Grid.SelectMany(gridCase => gridCase.Outcomes()).ToList();

        Assert.All(profiles, outcome => Assert.True(outcome.Profile.Equity.FreeEquity >= 0m));
        Assert.Contains(profiles, outcome =>
            outcome.Profile.NewDebt + outcome.StayingDebtOnTheProperty() > outcome.Result.Property.UpliftedValue);
    }

    // Every grid property is the customer's own value and so uplifted, so the two values the ratio could use differ.
    [Fact]
    public void Loan_to_value_is_the_debt_on_the_property_over_its_uplifted_value() =>
        Assert.All(Grid.SelectMany(gridCase => gridCase.Outcomes()), outcome =>
        {
            var upliftedValue = outcome.Result.Property.UpliftedValue;

            Assert.Equal(
                (outcome.Profile.NewDebt + outcome.StayingDebtOnTheProperty()) / upliftedValue,
                outcome.Profile.Equity.LoanToValue);
            Assert.NotEqual(outcome.Case.Property.Value, upliftedValue);
        });

    [Fact]
    public void An_empty_bond_price_table_makes_the_new_debt_what_the_moved_loans_owe_today()
    {
        var atPar = Grid.Where(gridCase => gridCase.Market.BondPriceTable.Points.Count == 0).ToList();

        Assert.NotEmpty(atPar);
        Assert.All(atPar.SelectMany(gridCase => gridCase.Outcomes()), outcome =>
            Assert.Equal(outcome.Moved().Sum(loan => loan.RemainingDebt), outcome.Profile.NewDebt));
    }

    // Two of the three markets price the moved debts' sum off par, so the new loan is not what the loans owe.
    [Fact]
    public void Every_plan_that_moves_a_loan_fits_its_new_loan_and_the_staying_mortgages_under_the_limit()
    {
        var profiles = Grid.SelectMany(gridCase => gridCase.Outcomes()).ToList();

        Assert.All(profiles.Where(outcome => outcome.Moved().Any()), outcome =>
        {
            Assert.Equal(outcome.NewDebt(), outcome.Profile.NewDebt, precision: 20);
            Assert.True(outcome.Profile.NewDebt + outcome.StayingMortgageDebt() <= outcome.Result.Property.LendingLimit);
        });
        Assert.Contains(profiles, outcome => outcome.Profile.Plan.Loans.Contains(LoanDecision.DoesNotFit));
        Assert.Contains(profiles, outcome => outcome.Result.Conversion.ConsolidationBondPrice != BondPriceTable.Par);
    }

    [Fact]
    public void The_moved_loans_values_add_up_to_the_saving_at_any_consolidation_price() =>
        Assert.All(Grid.SelectMany(gridCase => gridCase.Outcomes()).Where(outcome => outcome.Profile.MonthlySavings > 0m), outcome =>
            Assert.Equal(
                outcome.Positions(LoanDecision.Moved).Sum(position => outcome.Profile.Loans[position].MonthlySavingIfMoved),
                outcome.Profile.MonthlySavings,
                precision: 20));

    [Fact]
    public void Only_a_loan_that_saves_money_moves_and_every_other_says_why_it_stays() =>
        Assert.All(Grid.SelectMany(gridCase => gridCase.Outcomes()), outcome =>
            Assert.All(outcome.Profile.Plan.Loans.Zip(outcome.Profile.Loans), pair =>
            {
                var (decision, loan) = pair;

                Assert.Equal(decision == LoanDecision.CheaperAsItIs, loan.MonthlySavingIfMoved <= 0m);
            }));

    // A loan said not to fit would, added to the plan, push it over the limit; otherwise the plan saves too little.
    [Fact]
    public void A_loan_that_does_not_fit_would_take_the_plan_over_the_limit() =>
        Assert.All(Grid.SelectMany(gridCase => gridCase.Outcomes()), outcome =>
            Assert.All(outcome.Positions(LoanDecision.DoesNotFit), position =>
                Assert.True(outcome.With(position).NewDebt() + outcome.With(position).StayingMortgageDebt()
                    > outcome.Result.Property.LendingLimit)));

    [Fact]
    public void Every_saving_counts_only_the_moved_loans_as_the_staying_ones_cost_the_same_on_both_sides() =>
        Assert.All(Grid.SelectMany(gridCase => gridCase.Outcomes()), outcome =>
            Assert.Equal(
                decimal.Max(0m, outcome.MovedCurrentPayment() - outcome.Profile.Schedule.InitialMonthlyPayment),
                outcome.Profile.MonthlySavings,
                precision: 20));

    // Of two equally good sets the one holding the earlier loan moves, so reversing a tie can move the other set; a
    // staying bank loan stays on the property where a car loan does not, so only then may the equity differ.
    [Fact]
    public void Reversing_the_loans_reverses_their_breakdown_and_changes_nothing_but_the_equity_of_a_tie() =>
        Assert.All(Grid.Where(gridCase => gridCase.Loans.Length > 1), gridCase =>
        {
            var result = gridCase.Calculate();
            var reversedResult = (gridCase with { Loans = [.. Enumerable.Reverse(gridCase.Loans)] }).Calculate();
            RiskProfile[] ties =
            [
                .. result.Profiles
                    .Where(profile => !profile.Plan.Loans.SequenceEqual(reversedResult.Profile(profile.Risk).Plan.Loans.Reverse()))
                    .Select(profile => profile.Risk),
            ];

            Assert.Equivalent(
                WithoutEquity(RefinancingSummary.Of(result), ties),
                WithoutEquity(WithLoansReversed(RefinancingSummary.Of(reversedResult)), ties),
                strict: true);
        });

    private static RefinancingSummary WithLoansReversed(RefinancingSummary summary) =>
        summary with { Profiles = [.. summary.Profiles.Select(profile => profile with { Loans = [.. profile.Loans.Reverse()] })] };

    private static RefinancingSummary WithoutEquity(RefinancingSummary summary, RiskProfile[] risks) =>
        summary with
        {
            Profiles =
            [
                .. summary.Profiles.Select(profile =>
                    risks.Contains(profile.Risk) ? profile with { FreeEquity = 0m, LoanToValue = 0m } : profile),
            ],
        };

    private sealed record GridCase(ExistingLoan[] Loans, MarketAssumptions Market, PropertyInput Property)
    {
        public RefinancingResult Calculate() =>
            new RefinancingCalculationBuilder(Property, Loans, Market, TestZones.Approved).Build().Calculate();

        public IEnumerable<PlannedProfile> Outcomes()
        {
            var result = Calculate();

            return result.Profiles.Select(profile => new PlannedProfile(this, result, profile, profile.Plan.Loans));
        }

        public override string ToString() =>
            $"{string.Join(" + ", Loans.Select(Describe))} at {Market.BenchmarkRatePercent} %"
            + $" on {Property.Value} in {Property.Postcode}";

        private static string Describe(ExistingLoan loan) =>
            $"{loan.LoanCategory} {loan.RateType} {loan.Repayment} {loan.RemainingDebt}"
            + $" at {loan.RatePercent} % for {loan.RemainingTermYears} y";
    }

    // One profile's outcome with its plan's decisions, which a test can replace to ask about another plan.
    private sealed record PlannedProfile(
        GridCase Case,
        RefinancingResult Result,
        ProfileOutcome Profile,
        IReadOnlyList<LoanDecision> Decisions)
    {
        public IEnumerable<int> Positions(LoanDecision decision) =>
            Enumerable.Range(0, Decisions.Count).Where(position => Decisions[position] == decision);

        public PlannedProfile With(int position) =>
            this with { Decisions = [.. Decisions.Select((decision, at) => at == position ? LoanDecision.Moved : decision)] };

        public IEnumerable<ExistingLoan> Moved() => Positions(LoanDecision.Moved).Select(position => Case.Loans[position]);

        // The conversion's own price of the moved debts' sum, which is what the new loan borrows.
        public decimal NewDebt() =>
            Result.Conversion.NewDebtFor(Positions(LoanDecision.Moved).Sum(position => Result.Conversion.LoanDebts[position]));

        public decimal MovedCurrentPayment() =>
            Positions(LoanDecision.Moved).Sum(position => Result.Current.LoanMonthlyPayments[position]);

        public decimal StayingMortgageDebt() =>
            Staying().Where(LoanCategoryFacts.UsesLendingRoom).Sum(loan => loan.RemainingDebt);

        public decimal StayingDebtOnTheProperty() =>
            Staying().Where(LoanCategoryFacts.IsSecuredOnProperty).Sum(loan => loan.RemainingDebt);

        private IEnumerable<ExistingLoan> Staying() =>
            Case.Loans.Where((_, position) => Decisions[position] != LoanDecision.Moved);
    }
}
