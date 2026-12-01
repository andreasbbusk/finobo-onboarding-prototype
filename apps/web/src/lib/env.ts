import { z } from 'zod'

// No `/api` mount point: the API publishes every path at the root (see `getApiBaseUrl`).
const DEV_API_URL = 'http://localhost:4001'
// The Caddy host (README, HTTPS dev domains). localhost:3000 still passes CSRF as a same-origin request.
const DEV_WEB_APP_URL = 'https://app.finobo.dev'
// This value must also be set as `TrustedProxy:Secret` in the API's
// appsettings.Development.json, or the API ignores the forwarded client IP and rate-limits
// this server's egress IP instead. The example settings file ships that key blank.
const DEV_TRUSTED_PROXY_SECRET = 'dev-trusted-proxy-secret'

export function resolveApiUrl(): string | null {
  const configured = process.env.API_URL?.trim()
  if (configured) return configured.replace(/\/$/, '')
  if (process.env.NODE_ENV === 'development') return DEV_API_URL
  return null
}

export function resolveTrustedProxySecret(): string | null {
  const configured = process.env.TRUSTED_PROXY_SECRET?.trim()
  if (configured) return configured
  if (process.env.NODE_ENV === 'development') return DEV_TRUSTED_PROXY_SECRET
  return null
}

export function resolveOnboardingProofSecret(): string | null {
  const configured = process.env.ONBOARDING_PROOF_SECRET?.trim()
  if (configured) return configured
  if (process.env.NODE_ENV === 'development' || process.env.NODE_ENV === 'test') {
    return resolveTrustedProxySecret()
  }
  return null
}

export function resolveWebAppUrl(): string | null {
  const configured = process.env.WEB_APP_URL?.trim()
  if (configured) return configured.replace(/\/$/, '')
  if (process.env.NODE_ENV === 'development') return DEV_WEB_APP_URL
  return null
}

/**
 * Whether the production build is served over https, which Secure cookies and the https-only headers need.
 * Only an explicit http:// origin turns them off, so a missing or mistyped URL keeps them on. WebKit sends neither a
 * Secure cookie nor an upgraded asset to plain http, localhost included, which is why the e2e build needs this.
 */
export function servesHttps(): boolean {
  return process.env.NODE_ENV === 'production' && !/^http:\/\//i.test(resolveWebAppUrl() ?? '')
}

const serverEnvSchema = z.object({
  API_URL: z.url(),
  WEB_APP_URL: z.url(),
  NODE_ENV: z.enum(['development', 'test', 'production']).default('development'),
})

function emptyToUndefined(value: string | undefined): string | undefined {
  const trimmed = value?.trim()
  return trimmed === '' ? undefined : trimmed
}

const clientEnvSchema = z.object({
  VITE_SENTRY_DSN: z.url().optional(),
  VITE_SENTRY_RELEASE: z.string().optional(),
  VITE_POSTHOG_PROJECT_TOKEN: z.string().min(1).optional(),
  VITE_POSTHOG_HOST: z
    .url()
    .transform((value) => value.replace(/\/$/, ''))
    .optional(),
})

export const clientEnv = clientEnvSchema.parse({
  VITE_SENTRY_DSN: emptyToUndefined(import.meta.env.VITE_SENTRY_DSN),
  VITE_SENTRY_RELEASE: emptyToUndefined(import.meta.env.VITE_SENTRY_RELEASE),
  VITE_POSTHOG_PROJECT_TOKEN: emptyToUndefined(import.meta.env.VITE_POSTHOG_PROJECT_TOKEN),
  VITE_POSTHOG_HOST: emptyToUndefined(import.meta.env.VITE_POSTHOG_HOST),
})

export function parseServerEnv() {
  const apiUrl = resolveApiUrl()
  if (!apiUrl) {
    throw new Error('API_URL environment variable is required outside development')
  }
  const webAppUrl = resolveWebAppUrl()
  if (!webAppUrl) {
    throw new Error('WEB_APP_URL environment variable is required outside development')
  }
  return serverEnvSchema.parse({
    API_URL: apiUrl,
    WEB_APP_URL: webAppUrl,
    NODE_ENV: process.env.NODE_ENV,
  })
}

/**
 * Base URL for the API, **mount point included** — `API_URL` is used verbatim.
 *
 * No `/api` prefix is appended, so a future mount point is a config change (D89).
 */
export function getApiBaseUrl(): string {
  const apiUrl = resolveApiUrl()
  if (!apiUrl) {
    throw new Error('API_URL environment variable is required outside development')
  }
  return apiUrl
}

export function getApiBaseUrlOrNull(): string | null {
  return resolveApiUrl()
}
