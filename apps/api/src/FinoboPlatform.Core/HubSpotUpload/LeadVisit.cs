namespace FinoboPlatform.Core.HubSpotUpload;

/// <summary>The browser visit a lead was sent from, and the cookie consents given on it.</summary>
public sealed record LeadVisit
{
    /// <summary>Whether the visitor accepted marketing cookies.</summary>
    public required bool CookieConsentMarketing { get; init; }

    /// <summary>Whether the visitor accepted statistics cookies.</summary>
    public required bool CookieConsentStatistics { get; init; }

    /// <summary>The page URL the lead was sent from.</summary>
    public string? PageLocation { get; init; }

    /// <summary>The visitor's browser user agent.</summary>
    public string? UserAgent { get; init; }

    /// <summary>The visitor's PostHog distinct id.</summary>
    public string? PosthogDistinctId { get; init; }

    /// <summary>The IP the request is attributed to, the one the rate limiter keys on; null where there is none.</summary>
    public string? ClientIp { get; init; }
}
