namespace FinoboPlatform.Core.HubSpotUpload;

/// <summary>Marketing attribution as the browser sent it; every value is optional and verbatim.</summary>
public sealed record LeadAttribution
{
    /// <summary>The <c>utm_source</c> parameter.</summary>
    public string? UtmSource { get; init; }

    /// <summary>The <c>utm_medium</c> parameter.</summary>
    public string? UtmMedium { get; init; }

    /// <summary>The <c>utm_campaign</c> parameter.</summary>
    public string? UtmCampaign { get; init; }

    /// <summary>The <c>utm_content</c> parameter.</summary>
    public string? UtmContent { get; init; }

    /// <summary>Google Ads click id.</summary>
    public string? Gclid { get; init; }

    /// <summary>Meta Ads click id.</summary>
    public string? Fbclid { get; init; }

    /// <summary>TikTok Ads click id.</summary>
    public string? Ttclid { get; init; }

    /// <summary>HubSpot's visitor token from the <c>hubspotutk</c> cookie.</summary>
    public string? Hutk { get; init; }

    /// <summary>Partner attribution from the <c>fnb_np_attr</c> cookie.</summary>
    public string? NpPartnershipAttr { get; init; }

    /// <summary>Google Analytics client id.</summary>
    public string? Ga { get; init; }

    /// <summary>Google Analytics session.</summary>
    public string? GaSession { get; init; }

    /// <summary>Meta browser id.</summary>
    public string? Fbp { get; init; }

    /// <summary>Meta click id from the <c>_fbc</c> cookie.</summary>
    public string? Fbc { get; init; }

    /// <summary>Google Ads conversion linker.</summary>
    public string? GclAu { get; init; }

    /// <summary>TikTok browser id.</summary>
    public string? Ttp { get; init; }

    /// <summary>LinkedIn click id.</summary>
    public string? LiFatId { get; init; }

    /// <summary>The URL the visitor first landed on with UTM parameters.</summary>
    public string? LandingPage { get; init; }
}
