using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Calculators;

/// <summary>
/// The value-source spellings <c>property_value_source_check</c> admits, and how a submitted property's
/// estimate is attributed to one.
/// </summary>
public sealed class ValueSourcesTests
{
    [Theory]
    [InlineData(ValueSource.Avm, "avm")]
    [InlineData(ValueSource.LastSale, "last_sale")]
    [InlineData(ValueSource.PublicValuation, "public_valuation")]
    [InlineData(ValueSource.UserInput, "user_input")]
    public void Each_source_reads_back_from_its_wire_spelling(ValueSource source, string wireValue)
    {
        Assert.Equal(wireValue, source.WireValue());
        Assert.Equal(source, ValueSources.Parse(wireValue));
    }

    [Fact]
    public void Every_source_has_a_spelling() =>
        Assert.Equal(Enum.GetValues<ValueSource>(), ValueSources.All);

    [Theory]
    [InlineData("raadtilbolig")]
    [InlineData("vur")]
    [InlineData("Avm")]
    [InlineData(null)]
    public void A_spelling_outside_the_check_names_no_source(string? wireValue) =>
        Assert.False(ValueSources.TryParse(wireValue, out _));

    [Theory]
    [InlineData("avm", ValueSource.Avm)]
    [InlineData("last_sale", ValueSource.LastSale)]
    [InlineData("public_valuation", ValueSource.PublicValuation)]
    public void An_unedited_estimate_is_attributed_to_its_signal(string signal, ValueSource expected) =>
        Assert.Equal(expected, ValueSources.Of(AddressFixtures.Property() with { EstimatedValueSignal = signal }));

    [Fact]
    public void A_corrected_estimate_is_user_input_whatever_the_signal_said()
    {
        var corrected = AddressFixtures.Property() with { EstimatedValueSource = PropertyValueSources.UserInput };

        Assert.Equal(ValueSource.UserInput, ValueSources.Of(corrected));
        Assert.Equal(ValueSource.UserInput, ValueSources.Of(corrected with { EstimatedValueSignal = null }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("user_input")]
    [InlineData("vur")]
    public void An_estimate_with_no_published_signal_and_no_correction_has_no_source(string? signal) =>
        Assert.Null(ValueSources.Of(AddressFixtures.Property() with
        {
            EstimatedValueSignal = signal,
            EstimatedValueSource = PropertyValueSources.Raadtilbolig,
        }));

    [Fact]
    public void No_estimate_has_no_source_even_when_the_customer_touched_it() =>
        Assert.Null(ValueSources.Of(AddressFixtures.Property() with
        {
            EstimatedValue = null,
            EstimatedValueSource = PropertyValueSources.UserInput,
        }));
}
