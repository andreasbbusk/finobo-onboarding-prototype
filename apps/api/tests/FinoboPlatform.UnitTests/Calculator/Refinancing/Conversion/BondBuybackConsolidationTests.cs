using FinoboPlatform.Calculator.Refinancing.Conversion;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Examples;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Conversion;

// Every figure below follows by hand from the three-point or the five-point table.
public sealed class BondBuybackConsolidationTests
{
    private static readonly BondBuybackConsolidation Conversion = new();

    private static readonly BondPriceTable ThreePoints = new([new(1m, 95m), new(3m, 98m), new(5m, 100m)]);

    public static TheoryData<RateType> AnyRateType => new() { RateType.Fixed, RateType.Variable };

    [Fact]
    public void Prices_a_fixed_rate_mortgage_twice_so_1_000_000_at_98_then_99_becomes_970_200()
    {
        ExistingLoan[] loans = [Loan(LoanCategory.Mortgage, RateType.Fixed, 3m, 1_000_000m)];

        var outcome = Conversion.Convert(loans, TestMarkets.At(4m, ThreePoints));

        Assert.Equal([98m], outcome.LoanBondPrices);
        Assert.Equal([980_000m], outcome.LoanDebts);
        Assert.Equal((99m, 970_200m), (outcome.ConsolidationBondPrice, AllMoved(outcome)));
    }

    [Fact]
    public void Takes_a_variable_rate_mortgage_at_face_value_and_prices_only_the_sum_so_1_000_000_at_99_becomes_990_000()
    {
        ExistingLoan[] loans = [Loan(LoanCategory.Mortgage, RateType.Variable, 3m, 1_000_000m)];

        var outcome = Conversion.Convert(loans, TestMarkets.At(4m, ThreePoints));

        Assert.Equal([100m], outcome.LoanBondPrices);
        Assert.Equal([1_000_000m], outcome.LoanDebts);
        Assert.Equal(990_000m, AllMoved(outcome));
    }

    [Theory]
    [MemberData(nameof(AnyRateType))]
    public void Takes_a_bank_loan_at_face_value_whatever_its_rate_type_so_500_000_at_99_becomes_495_000(
        RateType rateType)
    {
        ExistingLoan[] loans = [Loan(LoanCategory.BankLoan, rateType, 3m, 500_000m)];

        var outcome = Conversion.Convert(loans, TestMarkets.At(4m, ThreePoints));

        Assert.Equal([100m], outcome.LoanBondPrices);
        Assert.Equal([500_000m], outcome.LoanDebts);
        Assert.Equal(495_000m, AllMoved(outcome));
    }

    [Fact]
    public void With_an_empty_table_every_price_is_par_so_example_1s_new_debt_is_its_2_450_000_debt()
    {
        var outcome = Conversion.Convert(SpecExample.One.Loans, SpecExample.Market);

        Assert.Equal((100m, 2_450_000m), (outcome.ConsolidationBondPrice, AllMoved(outcome)));
    }

    [Fact]
    public void Prices_example_1s_fixed_mortgage_at_102_and_its_2_486_000_sum_at_96_5_so_the_new_debt_is_2_398_990()
    {
        var outcome = Conversion.Convert(SpecExample.One.Loans, TestMarkets.FivePointMarket);

        Assert.Equal([102m, 100m, 100m], outcome.LoanBondPrices);
        Assert.Equal([1_836_000m, 400_000m, 250_000m], outcome.LoanDebts);
        Assert.Equal((96.5m, 2_398_990m), (outcome.ConsolidationBondPrice, AllMoved(outcome)));
    }

    [Fact]
    public void Rounds_nothing_so_1_000_001_is_bought_back_at_980_000_98_and_becomes_970_200_9702()
    {
        ExistingLoan[] loans = [Loan(LoanCategory.Mortgage, RateType.Fixed, 3m, 1_000_001m)];

        var outcome = Conversion.Convert(loans, TestMarkets.At(4m, ThreePoints));

        Assert.Equal([980_000.98m], outcome.LoanDebts);
        Assert.Equal(970_200.9702m, AllMoved(outcome));
    }

    [Fact]
    public void Prices_above_par_twice_so_1_000_000_at_102_then_102_becomes_1_040_400()
    {
        ExistingLoan[] loans = [Loan(LoanCategory.Mortgage, RateType.Fixed, 3m, 1_000_000m)];
        var aboveParEverywhere = new BondPriceTable([new BondPricePoint(3m, 102m)]);

        var outcome = Conversion.Convert(loans, TestMarkets.At(4m, aboveParEverywhere));

        Assert.Equal(1_040_400m, AllMoved(outcome));
    }

    [Fact]
    public void Prices_only_the_debt_it_is_given_so_a_moved_400_000_at_96_5_is_386_000()
    {
        var outcome = Conversion.Convert(SpecExample.One.Loans, TestMarkets.FivePointMarket);

        Assert.Equal(386_000m, outcome.NewDebtFor(400_000m));
    }

    private static decimal AllMoved(DebtConversionOutcome outcome) => outcome.NewDebtFor(outcome.LoanDebts.Sum());

    private static ExistingLoan Loan(LoanCategory category, RateType rateType, decimal ratePercent, decimal debt) =>
        new(category, rateType, Repayment.Amortising, ratePercent, 25, debt);
}
