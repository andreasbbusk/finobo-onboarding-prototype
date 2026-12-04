using FinoboPlatform.Core;

namespace FinoboPlatform.Infrastructure.Raadtilbolig;

/// <summary>Where Raadtilbolig is, what to present to it, and how long to wait.</summary>
public sealed class RaadtilboligOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Raadtilbolig";

    /// <summary>Autocomplete, relative to <see cref="BaseAddress"/>. Takes the query as a path segment.</summary>
    internal const string AutocompletePath = "v3/autocomplete";

    /// <summary>Property lookup, relative to <see cref="BaseAddress"/>. Takes the slug as a path segment.</summary>
    internal const string HousingPath = "v3/bolig";

    /// <summary>Rate quotes, relative to <see cref="BaseAddress"/>. Takes the quote request as its JSON body.</summary>
    internal const string RatesPath = "v3/rates";

    /// <summary>The API root.</summary>
    public Uri BaseAddress { get; set; } = new("https://api.raadtilbolig.dk/");

    /// <summary>
    /// Answer from the local snapshot or embedded demo homes. When true, the configured Cognito settings are ignored.
    /// </summary>
    public bool Seeded { get; set; }

    /// <summary>Optional local DAR/BBR snapshot used for address searches in seeded mode.</summary>
    public string? AddressCatalogPath { get; set; }

    /// <summary>The Cognito token endpoint, which is outside <see cref="BaseAddress"/>.</summary>
    public Uri? CognitoTokenUrl { get; set; }

    /// <summary>The client-credentials client id.</summary>
    public string? CognitoClientId { get; set; }

    /// <summary>The client-credentials secret.</summary>
    public string? CognitoClientSecret { get; set; }

    /// <summary>How long one search or rates attempt may wait for the API's response headers; a property lookup has none.</summary>
    public TimeSpan AttemptTimeout { get; set; } = Timeouts.RaadtilboligAttempt;

    /// <summary>The transport's deadline for a whole call: its token fetch, its attempts and reading the body.</summary>
    public TimeSpan TotalTimeout { get; set; } = Timeouts.RaadtilboligTotal;

    /// <summary>
    /// Retries of a transient failure on a safe method: one, as each search attempt holds a request open for
    /// <see cref="AttemptTimeout"/>. Polly rejects zero, so retries cannot be switched off here.
    /// </summary>
    public int MaxRetryAttempts { get; set; } = 1;

    /// <summary>Backoff before the retry.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>How long the Cognito token call may take.</summary>
    public TimeSpan TokenTimeout { get; set; } = Timeouts.RaadtilboligToken;

    /// <summary>
    /// How long before its stated expiry a token counts as spent. Without it, one fetched
    /// at the edge of its lifetime comes back 401 instead of being refetched.
    /// </summary>
    public TimeSpan TokenExpirySkew { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a token lasts when Cognito does not say. One hour: guessing short refetches
    /// needlessly, and guessing long presents a dead token no skew can rescue.
    /// </summary>
    public TimeSpan DefaultTokenLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Whether all three Cognito settings are present. Two of three counts as none, so a
    /// half-configured deployment fails visibly rather than presenting empty credentials.
    /// </summary>
    internal bool IsConfigured =>
        CognitoTokenUrl is not null
        && !string.IsNullOrWhiteSpace(CognitoClientId)
        && !string.IsNullOrWhiteSpace(CognitoClientSecret);
}
