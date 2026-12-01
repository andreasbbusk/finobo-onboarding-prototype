using FinoboPlatform.Core;

namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>Which HubSpot portal to reach, with what, and how long to wait.</summary>
public sealed class HubSpotOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "HubSpot";

    /// <summary>The API root.</summary>
    public Uri BaseAddress { get; set; } = new("https://api.hubapi.com/");

    /// <summary>The service key, from the vault secret <c>HubSpot--AccessToken</c>. Unset means nothing is sent.</summary>
    public string? AccessToken { get; set; }

    /// <summary>The portal the access token must belong to; every call is refused until HubSpot confirms it.</summary>
    public string? PortalId { get; set; }

    /// <summary>The calculator's custom event, whose name carries the portal id. Unset means the event is skipped.</summary>
    public string? CalculatorEventName { get; set; }

    /// <summary>How long one retryable attempt may wait for HubSpot's response headers.</summary>
    public TimeSpan AttemptTimeout { get; set; } = Timeouts.HubSpotAttempt;

    /// <summary>How long a call may take including its retry, the portal check and reading the body.</summary>
    public TimeSpan TotalTimeout { get; set; } = Timeouts.HubSpotTotal;

    /// <summary>The largest response body downloaded, far above any answer these calls expect.</summary>
    public long MaxResponseBytes { get; set; } = 1024 * 1024;

    /// <summary>Retries of a transient failure on a call that changes nothing. Polly rejects zero.</summary>
    public int MaxRetryAttempts { get; set; } = 1;

    /// <summary>Backoff before the retry.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// With no access token, whether to log each call rather than drop it silently. The host decides,
    /// having the <c>IHostEnvironment</c> this layer lacks.
    /// </summary>
    public bool LogWhenUnconfigured { get; set; }

    /// <summary>Whether the calculator event is configured for this portal.</summary>
    public bool HasCalculatorEvent => !string.IsNullOrWhiteSpace(CalculatorEventName);

    /// <summary>Whether a call can be sent at all.</summary>
    internal bool HasAccessToken => !string.IsNullOrWhiteSpace(AccessToken);
}
