using FinoboPlatform.Calculator.Refinancing.Conversion;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Conversion;

public sealed class DebtConversionOutcomeTests
{
    private static readonly ExistingLoan[] TwoLoans =
    [
        new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 3m, 25, 1_000_000m),
        new(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 7.5m, 10, 250_000m),
    ];

    [Fact]
    public void Buys_each_loan_back_at_its_own_price_so_1_000_000_at_98_and_250_000_at_par_owe_1_230_000()
    {
        var outcome = DebtConversionOutcome.Consolidated(TwoLoans, [98m, 100m], 100m);

        Assert.Equal([980_000m, 250_000m], outcome.LoanDebts);
        Assert.Equal(1_230_000m, outcome.NewDebtFor(outcome.LoanDebts.Sum()));
    }

    [Fact]
    public void Prices_the_moved_debt_at_the_consolidation_price_so_250_000_at_96_is_240_000()
    {
        var outcome = DebtConversionOutcome.Consolidated(TwoLoans, [98m, 100m], 96m);

        Assert.Equal((240_000m, 0m), (outcome.NewDebtFor(250_000m), outcome.NewDebtFor(0m)));
    }

    [Fact]
    public void Refuses_prices_that_do_not_price_every_loan() =>
        Assert.Throws<ArgumentException>("loanBondPrices", () => DebtConversionOutcome.Consolidated(TwoLoans, [98m], 100m));
}
