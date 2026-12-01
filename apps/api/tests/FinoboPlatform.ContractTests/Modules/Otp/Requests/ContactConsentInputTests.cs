using FinoboPlatform.Api.Modules.Otp.Requests;
using FinoboPlatform.Core.Modules.Person;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Otp.Requests;

public sealed class ContactConsentInputTests
{
    [Theory]
    [InlineData(true, "marketing_information granted")]
    [InlineData(true, "marketing_information granted", "one_to_one refused")]
    [InlineData(false, "marketing_information refused")]
    [InlineData(false, "one_to_one granted", "customer_service_communication granted")]
    [InlineData(false, "marketing_information granted", "marketing_information refused")]
    [InlineData(false, "marketing_information refused", "marketing_information granted")]
    public void Marketing_consent_needs_a_grant_and_no_refusal_beside_it(bool expected, params string[] decisions)
    {
        var consents = decisions.Select(Decision).ToList();

        Assert.Equal(expected, ContactConsentInput.HasMarketingConsent(consents));
    }

    /// <param name="decision">A wire consent type and <c>granted</c> or <c>refused</c>, space-separated.</param>
    private static ContactConsentInput Decision(string decision)
    {
        var parts = decision.Split(' ');

        return new ContactConsentInput { ConsentType = ConsentTypes.Parse(parts[0]), Granted = parts[1] == "granted" };
    }
}
