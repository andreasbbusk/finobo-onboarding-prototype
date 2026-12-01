using FinoboPlatform.Core.Modules.Person;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Person;

/// <summary>
/// The consent type's two halves: the enum the code uses and the strings the wire,
/// the check constraint and the route parameter all share.
/// </summary>
public sealed class ConsentTypeTests
{
    /// <summary>Every declared consent type, so a new one is covered without an edit here.</summary>
    public static TheoryData<ConsentType> EveryType => new(Enum.GetValues<ConsentType>());

    [Fact]
    public void Every_declared_type_is_in_the_display_order()
    {
        Assert.Equal(Enum.GetValues<ConsentType>(), ConsentTypes.All);
    }

    [Theory]
    [MemberData(nameof(EveryType))]
    public void Every_type_round_trips_through_its_wire_value(ConsentType type)
    {
        Assert.True(ConsentTypes.TryParse(type.WireValue(), out var parsed));
        Assert.Equal(type, parsed);
    }

    [Theory]
    [InlineData("MarketingInformation")]
    [InlineData("marketing")]
    [InlineData("")]
    [InlineData(null)]
    public void A_value_no_type_names_is_not_parsed(string? wireValue)
    {
        Assert.False(ConsentTypes.TryParse(wireValue, out _));
    }

    [Fact]
    public void Parsing_a_value_no_type_names_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ConsentTypes.Parse("marketing"));
    }
}
