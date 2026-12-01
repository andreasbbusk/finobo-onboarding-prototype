using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

// The client IP is not here: the API reads it from the trusted-proxy header pair the web tier sends.
/// <summary>The browser visit the lead was sent from, as the web tier saw it.</summary>
public sealed class Visit
{
    /// <summary>Whether the visitor accepted marketing cookies.</summary>
    [JsonPropertyName("cookieConsentMarketing")]
    public required bool CookieConsentMarketing { get; set; }

    /// <summary>Whether the visitor accepted statistics cookies.</summary>
    [JsonPropertyName("cookieConsentStatistics")]
    public required bool CookieConsentStatistics { get; set; }

    /// <summary>The page URL the lead was sent from.</summary>
    [JsonPropertyName("pageLocation")]
    [MaxLength(LeadFieldLengths.Url)]
    public string PageLocation { get; set; } = null!;

    /// <summary>The visitor's browser user agent. The API's own request carries the web tier's.</summary>
    [JsonPropertyName("userAgent")]
    [MaxLength(LeadFieldLengths.UserAgent)]
    public string UserAgent { get; set; } = null!;

    /// <summary>The visitor's PostHog distinct id. Sent only with statistics consent.</summary>
    [JsonPropertyName("posthogDistinctId")]
    [MaxLength(LeadFieldLengths.AnalyticsId)]
    public string PosthogDistinctId { get; set; } = null!;
}
