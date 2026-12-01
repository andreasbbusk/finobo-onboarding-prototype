using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Inputs;

public sealed class BondPricesTests
{
    public static TheoryData<decimal> PricesNotAboveZero => new() { 0m, -0.01m };

    [Fact]
    public void Refuses_a_negative_loan_position() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "pricesByLoanPosition",
            () => new BondPrices(new Dictionary<int, decimal> { [-1] = 98m }));

    [Theory]
    [MemberData(nameof(PricesNotAboveZero))]
    public void Refuses_a_price_not_above_zero(decimal price) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "pricesByLoanPosition",
            () => new BondPrices(new Dictionary<int, decimal> { [0] = price }));

    [Fact]
    public void Keeps_its_own_copy_so_a_later_change_to_the_given_prices_does_not_reach_it()
    {
        var given = new Dictionary<int, decimal> { [0] = 98m };
        var prices = new BondPrices(given);

        given[1] = 97m;

        Assert.Equal([0], prices.PricesByLoanPosition.Keys);
    }

    [Fact]
    public void Cannot_be_changed_through_the_dictionary_it_hands_out()
    {
        var prices = new BondPrices(new Dictionary<int, decimal> { [0] = 98m });

        Assert.Throws<NotSupportedException>(() => ((IDictionary<int, decimal>)prices.PricesByLoanPosition)[0] = -50m);
    }
}
