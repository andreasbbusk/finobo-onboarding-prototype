import '@tanstack/react-start/server-only'

import {
  CLIENT_IP_HEADER,
  POSTHOG_DISTINCT_ID_HEADER,
  POSTHOG_SESSION_ID_HEADER,
  PROXY_SECRET_HEADER,
} from '@finobo/api-contracts/shared'
import { configureApiTransport } from '@finobo/api-contracts/client'
import { getRequestHeader } from '@tanstack/react-start/server'

import { getOnboardingProofCookieHeader } from '~/lib/onboarding-proof'
import { getApiBaseUrl, resolveTrustedProxySecret } from '~/lib/env'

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

function getApiHeaders(): Record<string, string> {
  const headers = { ...getClientIpHeaders(), ...getAnalyticsHeaders() }

  const proofCookies = getOnboardingProofCookieHeader()
  if (proofCookies) headers.cookie = proofCookies

  return headers
}

export function configureWebApiTransport(): void {
  configureApiTransport({
    baseUrl: getApiBaseUrl,
    headers: getApiHeaders,
  })
}
