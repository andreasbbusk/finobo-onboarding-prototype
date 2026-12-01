using FinoboPlatform.Core.HubSpotUpload;

namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>The lead's attribution: campaign data always, each tracking id only under the consent covering it.</summary>
internal static class AttributionProperties
{
    /// <summary>Adds what <paramref name="attribution"/> carries and <paramref name="visit"/>'s consents allow.</summary>
    internal static void Add(ContactProperties properties, LeadAttribution? attribution, LeadVisit? visit)
    {
        if (attribution is null)
        {
            return;
        }

        // No visit is no consent. A gated id is left out rather than emptied, so a value an earlier
        // consented visit left on the contact stays.
        var marketingConsent = visit?.CookieConsentMarketing == true;
        var statisticsConsent = visit?.CookieConsentStatistics == true;
        AddCampaign(properties, attribution, marketingConsent, statisticsConsent);

        if (statisticsConsent)
        {
            AddStatisticsIds(properties, attribution);
        }

        if (marketingConsent)
        {
            AddMarketingIds(properties, attribution);
        }
    }

    private static void AddCampaign(
        ContactProperties properties,
        LeadAttribution attribution,
        bool marketingConsent,
        bool statisticsConsent)
    {
        properties.Set(ContactPropertyNames.UtmSource, LeadValue.PlainText(attribution.UtmSource));
        properties.Set(ContactPropertyNames.UtmMedium, LeadValue.PlainText(attribution.UtmMedium));
        properties.Set(ContactPropertyNames.UtmCampaign, LeadValue.PlainText(attribution.UtmCampaign));
        properties.Set(ContactPropertyNames.UtmContent, LeadValue.PlainText(attribution.UtmContent));
        properties.Set(FirstTouchProperties.LandingPage, LeadValue.PageUrl(attribution.LandingPage, marketingConsent, statisticsConsent));
    }

    private static void AddStatisticsIds(ContactProperties properties, LeadAttribution attribution)
    {
        properties.Set(FirstTouchProperties.Ga, LeadValue.TrackingId(attribution.Ga));
        properties.Set(FirstTouchProperties.GaSession, LeadValue.TrackingId(attribution.GaSession));
    }

    private static void AddMarketingIds(ContactProperties properties, LeadAttribution attribution)
    {
        var gclid = ClickId(attribution.Gclid);
        properties.Set(FirstTouchProperties.Gclid, gclid);
        properties.Set(FirstTouchProperties.GclidC, gclid);
        properties.Set(FirstTouchProperties.Fbclid, ClickId(attribution.Fbclid));
        properties.Set(FirstTouchProperties.Ttclid, ClickId(attribution.Ttclid));
        properties.Set(FirstTouchProperties.Fbp, LeadValue.TrackingId(attribution.Fbp));
        properties.Set(FirstTouchProperties.Fbc, LeadValue.TrackingId(attribution.Fbc));
        properties.Set(FirstTouchProperties.GclAu, LeadValue.TrackingId(attribution.GclAu));
        properties.Set(FirstTouchProperties.Ttp, LeadValue.TrackingId(attribution.Ttp));
        properties.Set(FirstTouchProperties.LiFatId, LeadValue.TrackingId(attribution.LiFatId));
        properties.Set(FirstTouchProperties.NpPartnershipAttr, LeadValue.TrackingId(attribution.NpPartnershipAttr));
        properties.Set(ContactPropertyNames.HubSpotUserToken, LeadValue.PlainText(attribution.Hutk));
    }

    // A URL click id is free text from the address bar, so it is stripped of markup before the template check.
    private static string? ClickId(string? value) => LeadValue.TrackingId(LeadValue.PlainText(value));
}
