using FinoboPlatform.Calculator.Refinancing.Conversion;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Conversion;

public sealed class BondPriceConversionTests
{
    private static readonly ExistingLoan[] TwoFixedMortgagesAndABankLoan =
    [
        new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 5m, 25, 1_800_000m),
        new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 3m, 25, 1_000_000m),
        new(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 7.5m, 10, 250_000m),
    ];

    [Fact]
    public void Takes_a_priced_loan_at_its_price_and_the_rest_from_the_replaced_conversion_so_1_800_000_at_90_is_1_620_000()
    {
        var conversion = Conversion(new Dictionary<int, decimal> { [0] = 90m });

        var outcome = conversion.Convert(TwoFixedMortgagesAndABankLoan, TestMarkets.FivePointMarket);

        Assert.Equal([90m, 94m, 100m], outcome.LoanBondPrices);
        Assert.Equal([1_620_000m, 940_000m, 250_000m], outcome.LoanDebts);
    }

    [Fact]
    public void Prices_any_loan_given_a_price_so_a_250_000_bank_loan_at_97_is_242_500()
    {
        var conversion = Conversion(new Dictionary<int, decimal> { [2] = 97m });

        var outcome = conversion.Convert(TwoFixedMortgagesAndABankLoan, TestMarkets.FivePointMarket);

        Assert.Equal((97m, 242_500m), (outcome.LoanBondPrices[2], outcome.LoanDebts[2]));
    }

    [Fact]
    public void Still_prices_the_sum_as_the_replaced_conversion_does_so_2_810_000_at_96_5_is_2_711_650()
    {
        var conversion = Conversion(new Dictionary<int, decimal> { [0] = 90m });

        var outcome = conversion.Convert(TwoFixedMortgagesAndABankLoan, TestMarkets.FivePointMarket);

        Assert.Equal((96.5m, 2_711_650m), (outcome.ConsolidationBondPrice, outcome.NewDebtFor(outcome.LoanDebts.Sum())));
    }

    [Fact]
    public void With_no_prices_gives_what_the_replaced_conversion_gives()
    {
        var market = TestMarkets.FivePointMarket;
        var withoutPrices = Conversion(new Dictionary<int, decimal>()).Convert(TwoFixedMortgagesAndABankLoan, market);
        var replaced = new BondBuybackConsolidation().Convert(TwoFixedMortgagesAndABankLoan, market);

        Assert.Equal(replaced.LoanBondPrices, withoutPrices.LoanBondPrices);
        Assert.Equal(replaced.LoanDebts, withoutPrices.LoanDebts);
        Assert.Equal(replaced.ConsolidationBondPrice, withoutPrices.ConsolidationBondPrice);
    }

    private static BondPriceConversion Conversion(Dictionary<int, decimal> prices) =>
        new(new BondPrices(prices), new BondBuybackConsolidation());
}
