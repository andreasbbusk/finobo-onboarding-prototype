namespace FinoboPlatform.Core.Contracts;

/// <summary>
/// Caps on the strings a lead, a booking or a calculation carries towards HubSpot, each v4's cap for the same field.
/// The PostHog id, which v4 left uncapped, and the consents are ours.
/// </summary>
public static class LeadFieldLengths
{
    /// <summary>An email address.</summary>
    public const int Email = 100;

    /// <summary>A UTM parameter or the Google Ads click id.</summary>
    public const int CampaignParameter = 255;

    /// <summary>An analytics or ads cookie: <c>_ga</c>, the GA session, <c>_fbp</c>, <c>_gcl_au</c>, <c>_ttp</c>.</summary>
    public const int TrackingCookie = 200;

    /// <summary>The Meta, TikTok and LinkedIn click ids, the <c>_fbc</c> cookie that embeds one, and the partner attribution.</summary>
    public const int ClickId = 500;

    /// <summary>The HubSpot visitor token.</summary>
    public const int HubSpotUserToken = 64;

    /// <summary>A page URL.</summary>
    public const int Url = 2000;

    /// <summary>A browser user agent. v4 cut it to this length where this contract refuses a longer one.</summary>
    public const int UserAgent = 512;

    /// <summary>A PostHog distinct or session id. PostHog itself caps a distinct id at 200.</summary>
    public const int AnalyticsId = 200;

    /// <summary>Consent decisions on one contact: far above the consent types there are.</summary>
    public const int Consents = 10;

    /// <summary>What the caller typed about a loan.</summary>
    public const int LoanNote = 2000;

    /// <summary>The caller's own words for a variable rate the list does not name.</summary>
    public const int OtherVariableRateType = 120;

    /// <summary>The caller's own words for a goal of kind <c>other</c>.</summary>
    public const int GoalFreeText = 2000;
}
