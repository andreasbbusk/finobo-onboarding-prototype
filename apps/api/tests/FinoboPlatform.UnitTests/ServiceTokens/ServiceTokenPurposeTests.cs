using FinoboPlatform.Core.ServiceTokens;
using Xunit;

namespace FinoboPlatform.UnitTests.ServiceTokens;

/// <summary>
/// The C# half of the spellings <c>service_token_purpose_chk</c> enumerates, so a rename fails
/// without Docker; <c>ServiceTokenRepositoryTests</c> holds the database half.
/// </summary>
public sealed class ServiceTokenPurposeTests
{
    [Theory]
    [InlineData(ServiceTokenPurpose.HubspotSync, "hubspot_sync")]
    public void Renders_the_spelling_the_column_stores(ServiceTokenPurpose purpose, string wireValue)
    {
        Assert.Equal(wireValue, purpose.WireValue());
    }

    [Fact]
    public void Carries_the_one_purpose_the_check_constraint_allows()
    {
        // hubspot_sync is kept with no caller for a planned integration (N9), so a tidy-up that drops it fails here first.
        Assert.Equal([ServiceTokenPurpose.HubspotSync], ServiceTokenPurposes.All);
    }

    [Fact]
    public void Reads_every_stored_spelling_back()
    {
        Assert.NotEmpty(ServiceTokenPurposes.All);
        Assert.All(ServiceTokenPurposes.All, purpose =>
        {
            Assert.True(ServiceTokenPurposes.TryParse(purpose.WireValue(), out var parsed));
            Assert.Equal(purpose, parsed);
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("HubspotSync")]
    [InlineData("hubspot-sync")]
    [InlineData("hubspot_sync ")]
    public void Refuses_anything_the_constraint_would(string? candidate)
    {
        Assert.False(ServiceTokenPurposes.TryParse(candidate, out _));
    }
}
