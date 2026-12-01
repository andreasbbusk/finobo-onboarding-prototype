using FinoboPlatform.HubSpotUpload.Writes;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.Writes;

public sealed class VerifiedPhoneWriteTests
{
    [Fact]
    public void The_number_is_written_spaced_to_phone_alone_with_the_onboarding_conversion_point()
    {
        var write = VerifiedPhoneWrite.From("  Anna.Jensen@Example.DK ", "+4512345678");

        Assert.Equal("anna.jensen@example.dk", write.Email);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["phone"] = "+45 12 34 56 78",
                ["konverteringspunkt__c"] = "Platform_Onboarding",
            },
            write.Properties);
    }
}
