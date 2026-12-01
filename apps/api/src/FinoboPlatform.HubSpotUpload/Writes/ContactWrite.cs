namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>One write to a contact as queued, its HubSpot properties built in the request that caused it.</summary>
/// <param name="Email">Trimmed and lowercased; HubSpot finds the contact by it.</param>
/// <param name="Properties">Only the keys this write sets; a value is never blank.</param>
/// <param name="Meeting">A booked meeting to log on the contact, carried by a new booking's write only.</param>
internal sealed record ContactWrite(string Email, IReadOnlyDictionary<string, string> Properties, MeetingWrite? Meeting = null)
{
    /// <summary>The <c>konverteringspunkt__c</c> every onboarding write sets but a booking and a yes to the economic check.</summary>
    internal const string ConversionPoint = "Platform_Onboarding";

    /// <summary>The <c>leadtype__c</c> of a contact who said yes to the economic check or booked a meeting.</summary>
    internal const string DiamondLeadType = "Diamant";

    /// <summary>The write of <paramref name="properties"/> to the contact found by <paramref name="email"/>.</summary>
    internal static ContactWrite For(string email, ContactProperties properties) =>
        new(email.Trim().ToLowerInvariant(), properties.Values);
}
