using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Inputs;

// The approved zones list four postcode ranges; the postcodes below sit inside them, on their ends and just past.
public sealed class ZoneUpliftsTests
{
    private static readonly ZoneUplifts Approved = TestZones.Approved;

    public static TheoryData<int> MajorCityPostcodes => new()
    {
        1050, 2100, 2000, 2999, 8000, 8270, 5000, 9000,
        1000, 5270, 9220,
    };

    public static TheoryData<int> OtherPostcodes => new()
    {
        4672, 6700, 7700, 3000, 8300, 9300,
        4999, 5271, 7999, 8271, 8999, 9221,
    };

    public static TheoryData<PropertyZone, decimal> UpliftByZone => new()
    {
        { PropertyZone.MajorCity, 13m },
        { PropertyZone.Unknown, 8m },
    };

    public static TheoryData<decimal> PercentsOutsideTheRange => new() { -0.01m, 100.01m };

    public static TheoryData<decimal> PercentsAtTheEnds => new() { 0m, 100m };

    public static TheoryData<int, int> RangesOutsideTheRange => new()
    {
        { 999, 2999 },
        { 1000, 10_000 },
        { 3000, 2999 },
        { 0, 0 },
    };

    [Theory]
    [MemberData(nameof(MajorCityPostcodes))]
    public void A_postcode_on_the_major_city_list_is_in_the_major_city_zone(int postcode) =>
        Assert.Equal(PropertyZone.MajorCity, Approved.ZoneOf(Property(postcode)));

    [Theory]
    [MemberData(nameof(OtherPostcodes))]
    public void A_postcode_off_the_list_is_in_the_unknown_zone(int postcode) =>
        Assert.Equal(PropertyZone.Unknown, Approved.ZoneOf(Property(postcode)));

    [Theory]
    [MemberData(nameof(UpliftByZone))]
    public void Each_zone_takes_its_own_uplift(PropertyZone zone, decimal upliftPercent) =>
        Assert.Equal(upliftPercent, Approved.UpliftPercent(zone));

    [Theory]
    [MemberData(nameof(TestZones.UpliftBySource), MemberType = typeof(TestZones))]
    public void Raises_a_value_whose_source_takes_it_by_its_zones_uplift_so_3_000_000_in_4672_is_3_240_000(
        ValueSource source,
        bool takesUplift)
    {
        var property = new PropertyInput(3_000_000m, source, 4672);

        Assert.Equal(
            takesUplift ? (8m, 3_240_000m) : (0m, 3_000_000m),
            (Approved.UpliftPercent(property), Approved.UpliftedValue(property)));
    }

    [Fact]
    public void An_empty_major_city_list_puts_every_postcode_off_it() =>
        Assert.Equal(PropertyZone.Unknown, new ZoneUplifts(13m, 8m, []).ZoneOf(Property(8000)));

    [Theory]
    [MemberData(nameof(PercentsOutsideTheRange))]
    public void An_uplift_outside_0_to_100_percent_is_refused_and_named(decimal percent) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "UnknownUpliftPercent",
            () => new ZoneUplifts(13m, percent, Approved.MajorCityPostcodes));

    [Theory]
    [MemberData(nameof(PercentsAtTheEnds))]
    public void An_uplift_of_0_or_100_percent_is_kept(decimal percent) =>
        Assert.Equal(percent, new ZoneUplifts(percent, 8m, []).MajorCityUpliftPercent);

    [Theory]
    [MemberData(nameof(RangesOutsideTheRange))]
    public void A_range_outside_1000_to_9999_or_ending_before_it_starts_is_refused(int first, int last) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "MajorCityPostcodes",
            () => new ZoneUplifts(13m, 8m, [new(1000, 2999), new(first, last)]));

    [Fact]
    public void A_range_of_one_postcode_is_kept() =>
        Assert.Equal(
            PropertyZone.MajorCity,
            new ZoneUplifts(13m, 8m, [new(6800, 6800)]).ZoneOf(Property(6800)));

    [Fact]
    public void Keeps_its_own_copy_of_the_list_it_was_given()
    {
        var ranges = new List<PostcodeRange> { new(1000, 2999) };
        var zones = new ZoneUplifts(13m, 8m, ranges);

        ranges.Clear();

        Assert.Equal([new PostcodeRange(1000, 2999)], zones.MajorCityPostcodes);
    }

    private static PropertyInput Property(int postcode) =>
        new(3_000_000m, ValueSource.PublicValuation, postcode);
}
