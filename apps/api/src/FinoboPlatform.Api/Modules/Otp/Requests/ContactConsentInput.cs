using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Api.Modules.Otp.Requests;

/// <summary>One consent decision taken on the contact form.</summary>
public sealed class ContactConsentInput
{
    /// <summary>
    /// Which consent: <c>marketing_information</c>, <c>customer_service_communication</c> or <c>one_to_one</c>.
    /// </summary>
    [JsonPropertyName("consentType")]
    public required ConsentType ConsentType { get; set; }

    // The `required` modifier and no [Required]: on a bool the attribute rejects only
    // null, so it would enforce nothing and `{}` would bind as false.
    /// <summary>Whether it was granted.</summary>
    [JsonPropertyName("granted")]
    public required bool Granted { get; set; }

    // Validation lets a consent type repeat, so one refusal outranks any grant beside it.
    /// <summary>Whether <paramref name="consents"/> grant <c>marketing_information</c> and refuse it nowhere.</summary>
    internal static bool HasMarketingConsent(IReadOnlyList<ContactConsentInput> consents)
    {
        var marketing = consents.Where(consent => consent.ConsentType == ConsentType.MarketingInformation).ToList();

        return marketing.Count > 0 && marketing.TrueForAll(consent => consent.Granted);
    }
}
