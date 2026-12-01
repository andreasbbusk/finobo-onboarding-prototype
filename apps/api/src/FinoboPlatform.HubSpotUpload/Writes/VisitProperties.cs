using FinoboPlatform.Core.HubSpotUpload;

namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>The lead's visit: the page and consents always, each identifier only under the consent covering it.</summary>
internal static class VisitProperties
{
    /// <summary>Adds what <paramref name="visit"/> carries; nothing where there is none.</summary>
    internal static void Add(ContactProperties properties, LeadVisit? visit)
    {
        if (visit is null)
        {
            return;
        }

        properties.Set(
            ContactPropertyNames.PageLocation,
            LeadValue.PageUrl(visit.PageLocation, visit.CookieConsentMarketing, visit.CookieConsentStatistics));
        properties.Set(ContactPropertyNames.CookieConsentMarketing, Checkbox(visit.CookieConsentMarketing));
        properties.Set(ContactPropertyNames.CookieConsentStatistics, Checkbox(visit.CookieConsentStatistics));

        if (visit.CookieConsentMarketing)
        {
            properties.Set(ContactPropertyNames.ClientIpAddress, visit.ClientIp);
            properties.Set(ContactPropertyNames.ClientUserAgent, visit.UserAgent);
        }

        if (visit.CookieConsentStatistics)
        {
            properties.Set(ContactPropertyNames.PosthogDistinctId, visit.PosthogDistinctId);
        }
    }

    private static string Checkbox(bool value) => value ? "true" : "false";
}
