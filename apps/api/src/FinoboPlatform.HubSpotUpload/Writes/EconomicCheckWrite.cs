namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>The answer to the economic check as a contact write: the result and the conversion point, and Diamant with its own conversion point on a yes.</summary>
internal static class EconomicCheckWrite
{
    private const string Yes = "Ja";

    private const string No = "Nej";

    // The change from Platform_Onboarding is what enrolls the lead in the portal's Diamant workflow, so it is never renamed.
    private const string DiamondConversionPoint = "Diamant: Platform_Onboarding";

    /// <summary>The write of the answer to the contact found by <paramref name="email"/>.</summary>
    internal static ContactWrite From(string email, bool accepted)
    {
        var properties = new ContactProperties();

        // A no leaves the lead type unset, so the portal's workflow can set its own.
        if (accepted)
        {
            properties.Set(ContactPropertyNames.LeadType, ContactWrite.DiamondLeadType);
        }

        properties.Set(ContactPropertyNames.EconomicCheckResult, accepted ? Yes : No);
        properties.Set(ContactPropertyNames.ConversionPoint, accepted ? DiamondConversionPoint : ContactWrite.ConversionPoint);

        return ContactWrite.For(email, properties);
    }
}
