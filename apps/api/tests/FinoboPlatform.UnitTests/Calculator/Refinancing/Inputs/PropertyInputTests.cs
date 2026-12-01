using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Inputs;

public sealed class PropertyInputTests
{
    public static TheoryData<int> PostcodesOutsideTheRange => new() { 0, 999, 10_000 };

    public static TheoryData<int> PostcodesAtTheEnds => new() { 1000, 9999 };

    [Fact]
    public void A_negative_value_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "Value",
            () => new PropertyInput(-0.01m, ValueSource.Avm, 8000));

    [Fact]
    public void A_value_of_0_is_kept() =>
        Assert.Equal(0m, new PropertyInput(0m, ValueSource.Avm, 8000).Value);

    [Theory]
    [MemberData(nameof(PostcodesOutsideTheRange))]
    public void A_postcode_outside_1000_to_9999_is_refused(int postcode) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "Postcode",
            () => new PropertyInput(3_000_000m, ValueSource.Avm, postcode));

    [Theory]
    [MemberData(nameof(PostcodesAtTheEnds))]
    public void A_postcode_of_1000_or_9999_is_kept(int postcode) =>
        Assert.Equal(postcode, new PropertyInput(3_000_000m, ValueSource.Avm, postcode).Postcode);

    [Fact]
    public void An_undefined_value_source_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            "ValueSource",
            () => new PropertyInput(3_000_000m, (ValueSource)7, 8000));

    [Fact]
    public void Keeps_every_field_as_given()
    {
        var property = new PropertyInput(3_000_000m, ValueSource.LastSale, 4672);

        Assert.Equal(
            (3_000_000m, ValueSource.LastSale, 4672),
            (property.Value, property.ValueSource, property.Postcode));
    }
}
