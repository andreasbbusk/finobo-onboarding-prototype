/**
 * Request headers the web tier adds to its API calls.
 *
 * The first two are trust-elevation headers for API rate limiting. All legitimate client traffic
 * reaches the API server-to-server from the web tier, so rate limiting keys on
 * the end-user IP forwarded by that tier — proven by a shared secret — and
 * falls back to the connection IP for direct callers. Optional on every
 * request: without a matching secret the API simply ignores them.
 */

/** End-user IP forwarded by the trusted web proxy (apps/web server runtime). */
export const CLIENT_IP_HEADER = 'x-finobo-client-ip'

/** Shared secret proving CLIENT_IP_HEADER came from our own web tier. */
export const PROXY_SECRET_HEADER = 'x-finobo-proxy-secret'

/**
 * The browser's PostHog ids, so the API's events join that visitor and their session replay.
 * Set on every server-function call and forwarded to the API only with statistics consent;
 * the API caps each at 200 characters and ignores a longer one.
 */
export const POSTHOG_DISTINCT_ID_HEADER = 'x-finobo-posthog-distinct-id'

/** See POSTHOG_DISTINCT_ID_HEADER. */
export const POSTHOG_SESSION_ID_HEADER = 'x-finobo-posthog-session-id'
