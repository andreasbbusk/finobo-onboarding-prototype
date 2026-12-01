using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Onboarding;

namespace FinoboPlatform.Api.Modules.Otp.Requests;

/// <summary>
/// Marketing attribution carried from the landing page. Every field is optional, and the browser
/// sends a cookie's value only where the visitor's cookie consent allows it.
/// </summary>
public sealed class Attribution
{
    /// <summary>The <c>utm_source</c> query parameter, verbatim.</summary>
    [JsonPropertyName("utmSource")]
    [MaxLength(LeadFieldLengths.CampaignParameter)]
    public string UtmSource { get; set; } = null!;

    /// <summary>The <c>utm_medium</c> query parameter, verbatim.</summary>
    [JsonPropertyName("utmMedium")]
    [MaxLength(LeadFieldLengths.CampaignParameter)]
    public string UtmMedium { get; set; } = null!;

    /// <summary>The <c>utm_campaign</c> query parameter, verbatim.</summary>
    [JsonPropertyName("utmCampaign")]
    [MaxLength(LeadFieldLengths.CampaignParameter)]
    public string UtmCampaign { get; set; } = null!;

    /// <summary>The <c>utm_term</c> query parameter, verbatim.</summary>
    [JsonPropertyName("utmTerm")]
    [MaxLength(LeadFieldLengths.CampaignParameter)]
    public string UtmTerm { get; set; } = null!;

    /// <summary>The <c>utm_content</c> query parameter, verbatim.</summary>
    [JsonPropertyName("utmContent")]
    [MaxLength(LeadFieldLengths.CampaignParameter)]
    public string UtmContent { get; set; } = null!;

    /// <summary>Google Ads click id.</summary>
    [JsonPropertyName("gclid")]
    [MaxLength(LeadFieldLengths.CampaignParameter)]
    public string Gclid { get; set; } = null!;

    /// <summary>Meta Ads click id.</summary>
    [JsonPropertyName("fbclid")]
    [MaxLength(LeadFieldLengths.ClickId)]
    public string Fbclid { get; set; } = null!;

    /// <summary>TikTok Ads click id.</summary>
    [JsonPropertyName("ttclid")]
    [MaxLength(LeadFieldLengths.ClickId)]
    public string Ttclid { get; set; } = null!;

    /// <summary>HubSpot visitor token from the <c>hubspotutk</c> cookie.</summary>
    [JsonPropertyName("hutk")]
    [MaxLength(LeadFieldLengths.HubSpotUserToken)]
    public string Hutk { get; set; } = null!;

    /// <summary>Partner attribution from the <c>fnb_np_attr</c> cookie, verbatim.</summary>
    [JsonPropertyName("npPartnershipAttr")]
    [MaxLength(LeadFieldLengths.ClickId)]
    public string NpPartnershipAttr { get; set; } = null!;

    /// <summary>Google Analytics client id from the <c>_ga</c> cookie.</summary>
    [JsonPropertyName("ga")]
    [MaxLength(LeadFieldLengths.TrackingCookie)]
    public string Ga { get; set; } = null!;

    /// <summary>Google Analytics session from the property's <c>_ga_…</c> cookie.</summary>
    [JsonPropertyName("gaSession")]
    [MaxLength(LeadFieldLengths.TrackingCookie)]
    public string GaSession { get; set; } = null!;

    /// <summary>Meta browser id from the <c>_fbp</c> cookie.</summary>
    [JsonPropertyName("fbp")]
    [MaxLength(LeadFieldLengths.TrackingCookie)]
    public string Fbp { get; set; } = null!;

    /// <summary>Meta click id from the <c>_fbc</c> cookie. Never built from <c>fbclid</c>.</summary>
    [JsonPropertyName("fbc")]
    [MaxLength(LeadFieldLengths.ClickId)]
    public string Fbc { get; set; } = null!;

    /// <summary>Google Ads conversion linker from the <c>_gcl_au</c> cookie.</summary>
    [JsonPropertyName("gclAu")]
    [MaxLength(LeadFieldLengths.TrackingCookie)]
    public string GclAu { get; set; } = null!;

    /// <summary>TikTok browser id from the <c>_ttp</c> cookie.</summary>
    [JsonPropertyName("ttp")]
    [MaxLength(LeadFieldLengths.TrackingCookie)]
    public string Ttp { get; set; } = null!;

    /// <summary>LinkedIn click id, from the URL first and the <c>li_fat_id</c> cookie otherwise.</summary>
    [JsonPropertyName("liFatId")]
    [MaxLength(LeadFieldLengths.ClickId)]
    public string LiFatId { get; set; } = null!;

    /// <summary>The http or https URL the visitor first landed on with UTM parameters.</summary>
    [JsonPropertyName("landingPage")]
    [MaxLength(LeadFieldLengths.Url)]
    public string LandingPage { get; set; } = null!;

    // Only the fields counted before the tracking cookies arrived: most consenting visitors carry a
    // cookie, so counting those would make the analytics flag true for nearly everyone.
    /// <summary>Whether a UTM parameter, a click id or the HubSpot token arrived.</summary>
    internal bool HasCampaignAttribution() =>
        new[] { UtmSource, UtmMedium, UtmCampaign, UtmTerm, UtmContent, Gclid, Fbclid, Ttclid, Hutk }
            .Any(value => value is not null);

    /// <summary>The UTM parameters, as the domain is told about them.</summary>
    internal UtmParameters Utm() => new(UtmSource, UtmMedium, UtmCampaign, UtmTerm, UtmContent);
}
