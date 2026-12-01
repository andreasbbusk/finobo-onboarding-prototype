using FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>
/// Reading an address out of the provider's two forms: the slug is ASCII-folded and the display
/// text is not.
/// </summary>
public sealed class AddressTextTests
{
    [Fact]
    public void A_standard_slug_splits_into_street_postcode_and_town()
    {
        var parsed = AddressText.ParseSlug("njalsgade-21-2300-kobenhavn-s");

        Assert.Equal(new ParsedAddress("njalsgade 21", 2300, "Kobenhavn S"), parsed);
    }

    [Theory]
    [InlineData("eksempelvej-1234-2300-kobenhavn-s", "eksempelvej 1234", 2300, "Kobenhavn S")]
    [InlineData("provegade-12-3-1234-8000-aarhus-c", "provegade 12 3 1234", 8000, "Aarhus C")]
    public void A_four_digit_house_or_door_number_stays_in_the_street_before_the_postcode(
        string slug,
        string street,
        int zipCode,
        string city) =>
        Assert.Equal(new ParsedAddress(street, zipCode, city), AddressText.ParseSlug(slug));

    [Fact]
    public void A_display_label_from_a_slug_is_title_cased()
    {
        var parsed = AddressText.ParseSlug("njalsgade-21-st-2300-kobenhavn-s");

        Assert.NotNull(parsed);
        Assert.Equal("Njalsgade 21 St, 2300 Kobenhavn S", AddressText.ComposeCased(parsed.Value));
    }

    [Theory]
    [InlineData("some-street-1-2300-kobenhavn-nv", "Kobenhavn NV")]
    [InlineData("some-street-1-8930-randers-no", "Randers NO")]
    public void A_compass_suffix_in_a_town_stays_uppercase(string slug, string expected) =>
        Assert.Equal(expected, AddressText.ParseSlug(slug)?.City);

    [Fact]
    public void Provider_text_keeps_its_Danish_characters_and_its_casing()
    {
        var parsed = AddressText.ParseDisplayLine("Udbyhøjvej 10, 8930 Randers NØ");

        Assert.Equal(new ParsedAddress("Udbyhøjvej 10", 8930, "Randers NØ"), parsed);
    }

    [Fact]
    public void A_display_line_splits_on_the_last_comma()
    {
        var parsed = AddressText.ParseDisplayLine("Ternevej 8 Udbyhøj, 8970 Havndal");

        Assert.Equal(new ParsedAddress("Ternevej 8 Udbyhøj", 8970, "Havndal"), parsed);
    }

    [Theory]
    [InlineData("udbyhøjvej", "no comma and no postcode")]
    [InlineData("Udbyhøjvej 10, Randers", "a comma but no postcode")]
    public void Text_that_is_not_a_full_address_parses_to_nothing(string text, string why)
    {
        Assert.Null(AddressText.ParseDisplayLine(text));
        Assert.NotEmpty(why);
    }

    [Theory]
    [InlineData("2300-kobenhavn-s", "nothing before the postcode")]
    [InlineData("njalsgade-21-2300", "nothing after it")]
    [InlineData("eksempelvej-1234-2300", "a four-digit house number and nothing after the postcode")]
    [InlineData("njalsgade-21-kobenhavn-s", "no postcode at all")]
    public void A_slug_without_a_postcode_between_two_parts_parses_to_nothing(string slug, string why)
    {
        Assert.Null(AddressText.ParseSlug(slug));
        Assert.NotEmpty(why);
    }
}
