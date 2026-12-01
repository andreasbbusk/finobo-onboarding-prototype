import '@tanstack/react-start/server-only'

import {
  CLIENT_IP_HEADER,
  POSTHOG_DISTINCT_ID_HEADER,
  POSTHOG_SESSION_ID_HEADER,
  PROXY_SECRET_HEADER,
} from '@finobo/api-contracts/shared'
import { configureApiTransport } from '@finobo/api-contracts/client'
import { RESOLVE_HOUSEHOLD_INVITE_ROUTE } from '@finobo/api-contracts/generated/routes'
import { getRequestHeader } from '@tanstack/react-start/server'

import { getOnboardingProofCookieHeader } from '~/lib/auth/onboarding-proof'
import { getAccessToken } from '~/lib/auth/session'
import { getApiBaseUrl, resolveTrustedProxySecret } from '~/lib/env'

// verify-email has no session to present: the registration is unfinished until its code comes back.
const PUBLIC_PATH_PREFIXES = [
  '/address/',
  '/auth/forgot-password',
  '/auth/login',
  '/auth/refresh',
  '/auth/signup',
  '/auth/verify-email',
  '/onboarding/',
  '/otp/',
] as const

function isPublicPath(path: string, method: string): boolean {
  const pathname = path.split('?')[0] ?? path
  if (PUBLIC_PATH_PREFIXES.some((prefix) => pathname.startsWith(prefix))) return true
  // GET /household/invite is the mailed landing lookup. POST/DELETE on the same
  // path send and revoke and need a session.
  return method.toUpperCase() === 'GET' && pathname === RESOLVE_HOUSEHOLD_INVITE_ROUTE
}

function getClientIpHeaders(): Record<string, string> {
  const secret = resolveTrustedProxySecret()
  if (!secret) return {}

  // The ingress appends the address it saw as the last entry; anything left of it, and
  // x-real-ip, is whatever the browser sent.
  const clientIp = getRequestHeader('x-forwarded-for')?.split(',').at(-1)?.trim()
  if (!clientIp) return {}

  return { [CLIENT_IP_HEADER]: clientIp, [PROXY_SECRET_HEADER]: secret }
}

// The browser's PostHog ids, set by the analytics function middleware in start.ts.
function getAnalyticsHeaders(): Record<string, string> {
  const headers: Record<string, string> = {}
  for (const name of [POSTHOG_DISTINCT_ID_HEADER, POSTHOG_SESSION_ID_HEADER]) {
    const value = getRequestHeader(name)
    if (value) headers[name] = value
  }
  return headers
}

function getApiHeaders(path: string, method: string): Record<string, string> {
  const headers = { ...getClientIpHeaders(), ...getAnalyticsHeaders() }

  const proofCookies = getOnboardingProofCookieHeader()
  if (proofCookies) headers.cookie = proofCookies

  const accessToken = getAccessToken()
  if (accessToken && !isPublicPath(path, method)) {
    headers.Authorization = `Bearer ${accessToken}`
  }

  return headers
}

export function configureWebApiTransport(): void {
  configureApiTransport({
    baseUrl: getApiBaseUrl,
    headers: ({ path, method }) => getApiHeaders(path, method),
  })
}
