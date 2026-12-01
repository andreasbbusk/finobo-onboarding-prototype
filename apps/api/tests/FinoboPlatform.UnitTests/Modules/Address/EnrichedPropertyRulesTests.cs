using System.Text.Json;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>
/// The value-level half of <c>enrichedPropertySchema</c> in <c>packages/api-contracts/overlays/index.ts</c>:
/// a stored blob the contract would reject is a cache miss, not a 500.
/// </summary>
public sealed class EnrichedPropertyRulesTests
{
    [Fact]
    public void A_property_within_every_bound_is_satisfied() =>
        Assert.True(EnrichedPropertyRules.Satisfied(AddressFixtures.Property()));

    [Theory]
    [InlineData(1000)]
    [InlineData(2300)]
    [InlineData(9999)]
    public void A_postcode_inside_the_Danish_range_is_satisfied(int zipCode) =>
        Assert.True(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { ZipCode = zipCode }));

    [Theory]
    [InlineData(0)]
    [InlineData(999)]
    [InlineData(10_000)]
    public void A_postcode_outside_the_Danish_range_is_not(int zipCode) =>
        Assert.False(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { ZipCode = zipCode }));

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(9999)]
    public void A_size_from_0_to_9999_or_none_is_satisfied(int? squareMeters) =>
        Assert.True(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { SquareMeters = squareMeters }));

    [Theory]
    [InlineData(-1)]
    [InlineData(10_000)]
    public void A_size_outside_0_to_9999_is_not(int squareMeters) =>
        Assert.False(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { SquareMeters = squareMeters }));

    [Fact]
    public void A_street_at_the_bound_is_satisfied_and_one_over_it_is_not()
    {
        var atBound = new string('x', EnrichedPropertyRules.AddressMaxLength);

        Assert.True(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { Address = atBound }));
        Assert.False(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { Address = atBound + "x" }));
    }

    [Fact]
    public void A_town_at_the_bound_is_satisfied_and_one_over_it_is_not()
    {
        var atBound = new string('x', EnrichedPropertyRules.CityMaxLength);

        Assert.True(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { City = atBound }));
        Assert.False(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { City = atBound + "x" }));
    }

    [Fact]
    public void A_stored_null_where_the_contract_has_no_null_is_not_satisfied()
    {
        // The contract's fields are non-nullable and a stored null reaches the record
        // anyway, because RespectNullableAnnotations is off by default.
        Assert.False(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { Address = null! }));
        Assert.False(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { City = null! }));
    }

    [Theory]
    [InlineData("raadtilbolig")]
    [InlineData("user_input")]
    public void A_known_value_source_is_satisfied(string source) =>
        Assert.True(EnrichedPropertyRules.Satisfied(
            AddressFixtures.Property() with { EstimatedValueSource = source }));

    [Theory]
    [InlineData("bbr")]
    [InlineData("Raadtilbolig")]
    public void A_value_source_the_contract_does_not_publish_is_not(string source) =>
        Assert.False(EnrichedPropertyRules.Satisfied(
            AddressFixtures.Property() with { EstimatedValueSource = source }));

    [Theory]
    [InlineData("avm")]
    [InlineData("last_sale")]
    [InlineData("public_valuation")]
    public void An_estimate_with_a_published_signal_is_satisfied(string signal) =>
        Assert.True(EnrichedPropertyRules.Satisfied(
            AddressFixtures.Property() with { EstimatedValueSignal = signal }));

    [Theory]
    [InlineData("vur")]
    [InlineData("user_input")]
    [InlineData("Avm")]
    public void A_signal_the_contract_does_not_publish_is_not(string signal) =>
        Assert.False(EnrichedPropertyRules.Satisfied(
            AddressFixtures.Property() with { EstimatedValueSignal = signal }));

    [Fact]
    public void An_estimate_without_its_signal_is_not_satisfied() =>
        Assert.False(EnrichedPropertyRules.Satisfied(
            AddressFixtures.Property() with { EstimatedValueSignal = null }));

    [Fact]
    public void No_estimate_is_satisfied_without_a_signal_and_not_with_one()
    {
        var unvalued = AddressFixtures.Property() with { EstimatedValue = null };

        Assert.True(EnrichedPropertyRules.Satisfied(unvalued with { EstimatedValueSignal = null }));
        Assert.False(EnrichedPropertyRules.Satisfied(unvalued with { EstimatedValueSignal = "avm" }));
    }

    [Fact]
    public void A_registered_debt_with_two_decimals_is_satisfied_and_one_with_more_is_not()
    {
        static EnrichedProperty WithDebt(decimal debt) =>
            AddressFixtures.Property() with
            {
                RegisteredLoans = [AddressFixtures.Loan(LoanCategories.Mortgage, debt, 4.38m, 26)],
            };

        Assert.True(EnrichedPropertyRules.Satisfied(WithDebt(2_400_000.01m)));
        Assert.False(EnrichedPropertyRules.Satisfied(WithDebt(2_400_000.005m)));
    }

    [Fact]
    public void An_absent_provenance_blob_is_satisfied() =>
        Assert.True(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { EnrichmentData = null }));

    [Fact]
    public void A_provenance_blob_at_the_cap_is_satisfied_and_one_over_it_is_not()
    {
        var atCap = AddressFixtures.BlobOfJsonLength(EnrichedPropertyRules.EnrichmentDataMaxJsonLength);
        var overCap = AddressFixtures.BlobOfJsonLength(EnrichedPropertyRules.EnrichmentDataMaxJsonLength + 1);

        Assert.Equal(
            EnrichedPropertyRules.EnrichmentDataMaxJsonLength,
            EnrichedPropertyRules.SerializedLengthOf(atCap));
        Assert.True(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { EnrichmentData = atCap }));
        Assert.False(EnrichedPropertyRules.Satisfied(AddressFixtures.Property() with { EnrichmentData = overCap }));
    }

    [Fact]
    public void A_Danish_provenance_value_is_measured_as_JavaScript_measures_it()
    {
        // The cap counts encoded characters, and the default encoder escapes non-ASCII, so a Danish
        // value costs six characters instead of one.
        var blob = AddressFixtures.Blob("city", "København Ø");

        Assert.Equal(
            """{"city":"København Ø"}""".Length,
            EnrichedPropertyRules.SerializedLengthOf(blob));
    }

    [Fact]
    public void A_property_with_no_optional_values_serializes_without_their_keys()
    {
        var json = JsonSerializer.Serialize(
            AddressFixtures.Property() with
            {
                EstimatedValueSignal = null,
                EstimatedValueSource = null,
                EnrichmentData = null,
            });

        Assert.DoesNotContain("estimatedValueSignal", json, StringComparison.Ordinal);
        Assert.DoesNotContain("estimatedValueSource", json, StringComparison.Ordinal);
        Assert.DoesNotContain("enrichmentData", json, StringComparison.Ordinal);
        Assert.Contains("\"propertyType\":\"Ejerlejlighed\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void The_street_and_the_town_are_trimmed_where_they_are_set()
    {
        var property = AddressFixtures.Property() with { Address = "  Njalsgade 21  ", City = "  Kbh  " };

        Assert.Equal("Njalsgade 21", property.Address);
        Assert.Equal("Kbh", property.City);
    }

    [Fact]
    public void The_suggestion_trims_the_same_two_fields()
    {
        // Unreachable through the mapper, but the contract field is z.string().trim(), and a second
        // producer of this record would reintroduce the difference silently.
        var suggestion = new AddressSuggestion(
            "njalsgade-21-2300-kobenhavn-s",
            "Njalsgade 21, 2300 København S")
        {
            Address = "  Njalsgade 21  ",
            ZipCode = 2300,
            City = "  København S  ",
        };

        Assert.Equal("Njalsgade 21", suggestion.Address);
        Assert.Equal("København S", suggestion.City);
    }
}
