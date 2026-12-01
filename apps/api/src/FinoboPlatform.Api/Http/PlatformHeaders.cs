namespace FinoboPlatform.Api.Http;

/// <summary>
/// Request headers exchanged with <c>apps/web</c>, restated from <c>packages/api-contracts</c>;
/// <c>CrossLanguageContractTests</c> fails on drift.
/// </summary>
public static class PlatformHeaders
{
    /// <summary>The end-user IP forwarded by our own web tier.</summary>
    public const string ClientIp = "x-finobo-client-ip";

    /// <summary>Shared secret proving a request came from our own web tier, which vouches for its <see cref="ClientIp"/> and trace context.</summary>
    public const string ProxySecret = "x-finobo-proxy-secret";

    /// <summary>The browser's PostHog distinct id, forwarded by the web tier only with statistics consent.</summary>
    public const string PosthogDistinctId = "x-finobo-posthog-distinct-id";

    /// <summary>The browser's PostHog session id, under the same consent.</summary>
    public const string PosthogSessionId = "x-finobo-posthog-session-id";
}
