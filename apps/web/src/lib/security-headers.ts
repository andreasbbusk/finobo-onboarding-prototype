/**
 * Security headers ported from the v4 loan calculator
 * (`server/platform/http/securityHeaders.ts`), so marketing tags that run
 * there run here too. Dropped from v4: its own Turnstile and CloudFront
 * font hosts, and the Meta CAPI hosts that only fed the
 * server-side conversions DSB-66 removed.
 *
 * `'unsafe-eval'`: the GTM web container evaluates Custom HTML tags,
 * Custom JS variables and trigger conditions with `eval()`/`new Function()`.
 * `'unsafe-inline'`: Start injects inline hydration scripts, and v4 runs
 * without a nonce for the same reason (Batch 234.24).
 */

const SCRIPT_SRC = [
  "'self'",
  "'unsafe-inline'",
  "'unsafe-eval'",
  // The onboarding footer's TrustBox.
  'https://widget.trustpilot.com',
  // GTM loader (etskrrwe.finobo.dk) and server container (finobo.dk/wja8yrd6k).
  'https://finobo.dk',
  'https://*.finobo.dk',
  'https://www.googletagmanager.com',
  'https://*.googletagmanager.com',
  'https://connect.facebook.net',
  'https://analytics.tiktok.com',
  'https://*.tiktok.com',
  'https://*.tiktokw.us',
  'https://www.google-analytics.com',
  'https://*.google-analytics.com',
  'https://www.googleadservices.com',
  'https://googleads.g.doubleclick.net',
  'https://pagead2.googlesyndication.com',
  'https://snap.licdn.com',
  'https://px.ads.linkedin.com',
  'https://www.redditstatic.com',
  'https://*.reddit.com',
  'https://policy.app.cookieinformation.com',
  'https://*.cookieinformation.com',
  'https://bzrcdn.openai.com',
  'https://*.posthog.com',
  'https://bat.bing.com',
  'https://js-eu1.hs-scripts.com',
  'https://*.hs-scripts.com',
  'https://cdn.nordpar.com',
]

const STYLE_SRC = [
  "'self'",
  "'unsafe-inline'",
  'https://*.posthog.com',
  'https://policy.app.cookieinformation.com',
  'https://*.cookieinformation.com',
]

const IMG_SRC = [
  "'self'",
  'data:',
  'blob:',
  'https://widget.trustpilot.com',
  'https://*.trustpilot.com',
  // The Cookie Information banner logo is hosted on the finobo.dk apex.
  'https://finobo.dk',
  'https://*.finobo.dk',
  'https://www.googletagmanager.com',
  'https://www.google-analytics.com',
  'https://*.google-analytics.com',
  'https://*.analytics.google.com',
  'https://www.google.com',
  'https://google.com',
  'https://*.google.com',
  'https://www.google.dk',
  'https://www.google.fr',
  'https://www.google.de',
  'https://www.facebook.com',
  'https://*.facebook.com',
  'https://analytics.tiktok.com',
  'https://*.tiktok.com',
  'https://px.ads.linkedin.com',
  'https://*.licdn.com',
  'https://www.redditstatic.com',
  'https://*.reddit.com',
  'https://googleads.g.doubleclick.net',
  'https://stats.g.doubleclick.net',
  'https://pagead2.googlesyndication.com',
  'https://www.googleadservices.com',
  'https://bzr.openai.com',
  'https://*.posthog.com',
  'https://bat.bing.com',
  'https://c.bing.com',
  'https://track-eu1.hubspot.com',
  'https://*.hubspot.com',
  'https://policy.app.cookieinformation.com',
  'https://*.cookieinformation.com',
]

const FONT_SRC = [
  "'self'",
  'https://fonts.gstatic.com',
  'https://*.posthog.com',
  'https://policy.app.cookieinformation.com',
  'https://*.cookieinformation.com',
]

const CONNECT_SRC = [
  "'self'",
  'https://dk.trustpilot.com',
  'https://widget.trustpilot.com',
  // sGTM endpoints and the PostHog proxy (d.finobo.dk).
  'https://finobo.dk',
  'https://*.finobo.dk',
  'https://www.googletagmanager.com',
  'https://www.google-analytics.com',
  'https://*.google-analytics.com',
  'https://*.analytics.google.com',
  'https://www.google.com',
  'https://google.com',
  'https://www.google.dk',
  'https://www.google.fr',
  'https://www.google.de',
  'https://www.facebook.com',
  'https://*.facebook.com',
  'https://connect.facebook.net',
  'https://analytics.tiktok.com',
  'https://*.tiktok.com',
  'https://*.tiktokw.us',
  'https://px.ads.linkedin.com',
  'https://*.licdn.com',
  'https://*.reddit.com',
  'https://googleads.g.doubleclick.net',
  'https://stats.g.doubleclick.net',
  'https://pagead2.googlesyndication.com',
  'https://www.googleadservices.com',
  'https://ad.doubleclick.net',
  'https://policy.app.cookieinformation.com',
  'https://*.cookieinformation.com',
  'https://bzr.openai.com',
  'https://bzrcdn.openai.com',
  'https://*.posthog.com',
  'https://bat.bing.com',
  'https://c.bing.com',
  'https://js-eu1.hs-analytics.net',
  'https://*.hs-analytics.net',
  'https://track-eu1.hubspot.com',
  'https://api-eu1.hubapi.com',
  'https://*.hubspot.com',
  'https://cdn.nordpar.com',
  // Sentry browser SDK (EU region ingest).
  'https://*.ingest.de.sentry.io',
]

const FRAME_SRC = [
  "'self'",
  'https://widget.trustpilot.com',
  // finobo.dk hosts the iframe the CMP uses for cross-domain consent sync.
  'https://finobo.dk',
  'https://*.finobo.dk',
  'https://www.googletagmanager.com',
  'https://td.doubleclick.net',
  'https://www.facebook.com',
  'https://*.facebook.com',
  'https://*.reddit.com',
  'https://policy.app.cookieinformation.com',
  'https://*.cookieinformation.com',
]

export function buildContentSecurityPolicy(isProduction: boolean): string {
  return [
    "default-src 'self'",
    `script-src ${SCRIPT_SRC.join(' ')}`,
    `style-src ${STYLE_SRC.join(' ')}`,
    `img-src ${IMG_SRC.join(' ')}`,
    `font-src ${FONT_SRC.join(' ')}`,
    `connect-src ${CONNECT_SRC.join(' ')}`,
    `frame-src ${FRAME_SRC.join(' ')}`,
    // PostHog session recording runs in a blob worker.
    "worker-src 'self' blob:",
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "frame-ancestors 'self' https://finobo.dk https://*.finobo.dk",
    // Plain-HTTP local servers would break if their requests were upgraded.
    ...(isProduction ? ['upgrade-insecure-requests'] : []),
  ].join('; ')
}

export function buildSecurityHeaders(isProduction: boolean): Headers {
  return new Headers({
    'Content-Security-Policy': buildContentSecurityPolicy(isProduction),
    'X-Content-Type-Options': 'nosniff',
    'X-XSS-Protection': '0',
    'Referrer-Policy': 'strict-origin-when-cross-origin',
    'Permissions-Policy':
      'camera=(), microphone=(), geolocation=(), payment=(), usb=(), magnetometer=(), gyroscope=(), accelerometer=(), interest-cohort=()',
    'Cross-Origin-Opener-Policy': 'same-origin',
    // finobo.dk embeds share the eTLD+1, so same-site is enough.
    'Cross-Origin-Resource-Policy': 'same-site',
    ...(isProduction
      ? { 'Strict-Transport-Security': 'max-age=31536000; includeSubDomains; preload' }
      : {}),
  })
}
