using FinoboPlatform.Calculator.Refinancing.Equity;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Equity;

// The approved zones raise a user-input value 13 % in 5000 and 8000 and 8 % in 4672, so each figure follows by hand.
public sealed class PropertyPositionTests
{
    private static readonly ZoneUplifts Zones = TestZones.Approved;

    private static readonly MarketAssumptions Market = TestMarkets.At(4m);

    [Fact]
    public void Uplifts_a_user_input_value_off_the_list_by_8_percent_so_3_000_000_is_3_240_000_and_lends_2_592_000()
    {
        var property = PropertyPosition.Of(Property(3_000_000m, 4672), Zones, Market);

        Assert.Equal(
            (3_000_000m, PropertyZone.Unknown, 8m, 3_240_000m, 2_592_000m),
            (property.Value, property.Zone, property.UpliftPercent, property.UpliftedValue, property.LendingLimit));
    }

    [Fact]
    public void Uplifts_a_user_input_value_in_8000_by_13_percent_to_3_390_000()
    {
        var property = PropertyPosition.Of(Property(3_000_000m, 8000), Zones, Market);

        Assert.Equal(
            (PropertyZone.MajorCity, 13m, 3_390_000m),
            (property.Zone, property.UpliftPercent, property.UpliftedValue));
    }

    [Theory]
    [MemberData(nameof(TestZones.UpliftBySource), MemberType = typeof(TestZones))]
    public void Uplifts_a_source_that_takes_it_so_3_000_000_in_8000_is_3_390_000_and_otherwise_stays_3_000_000(
        ValueSource source,
        bool takesUplift)
    {
        var property = PropertyPosition.Of(new PropertyInput(3_000_000m, source, 8000), Zones, Market);

        Assert.Equal(PropertyZone.MajorCity, property.Zone);
        Assert.Equal(
            takesUplift ? (13m, 3_390_000m) : (0m, 3_000_000m),
            (property.UpliftPercent, property.UpliftedValue));
    }

    [Fact]
    public void Lends_the_markets_limit_of_the_uplifted_value_so_60_percent_of_3_390_000_is_2_034_000()
    {
        var market = new MarketAssumptions(4m, 60m, TestMarkets.NoBondPrices, MarketSource.Configured);

        Assert.Equal(2_034_000m, PropertyPosition.Of(Property(3_000_000m, 8000), Zones, market).LendingLimit);
    }

    [Fact]
    public void Keeps_the_uplifted_value_and_the_limit_unrounded_so_2_500_005_in_8000_is_2_825_005_65()
    {
        var property = PropertyPosition.Of(Property(2_500_005m, 8000), Zones, Market);

        Assert.Equal((2_825_005.65m, 2_260_004.52m), (property.UpliftedValue, property.LendingLimit));
    }

    [Fact]
    public void Keeps_a_value_of_0_as_given_so_it_lends_nothing()
    {
        var property = PropertyPosition.Of(Property(0m, 4672), Zones, Market);

        Assert.Equal((8m, 0m, 0m), (property.UpliftPercent, property.UpliftedValue, property.LendingLimit));
    }

    private static PropertyInput Property(decimal value, int postcode) =>
        new(value, ValueSource.UserInput, postcode);
}
