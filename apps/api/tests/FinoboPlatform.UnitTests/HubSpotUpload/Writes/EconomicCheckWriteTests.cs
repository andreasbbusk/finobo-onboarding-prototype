using FinoboPlatform.HubSpotUpload.Writes;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.Writes;

public sealed class EconomicCheckWriteTests
{
    [Fact]
    public void A_yes_writes_diamant_the_ja_result_and_the_diamant_conversion_point_and_nothing_else()
    {
        var write = EconomicCheckWrite.From("anna@example.dk", accepted: true);

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["leadtype__c"] = "Diamant",
                ["resultat__ja_nej_til_okonomitjek_2"] = "Ja",
                ["konverteringspunkt__c"] = "Diamant: Platform_Onboarding",
            },
            write.Properties);
    }

    [Fact]
    public void A_no_writes_the_nej_result_and_the_onboarding_conversion_point_and_no_lead_type()
    {
        var write = EconomicCheckWrite.From("anna@example.dk", accepted: false);

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["resultat__ja_nej_til_okonomitjek_2"] = "Nej",
                ["konverteringspunkt__c"] = "Platform_Onboarding",
            },
            write.Properties);
    }
}
