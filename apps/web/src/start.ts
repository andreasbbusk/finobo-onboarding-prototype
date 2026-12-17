import { createMiddleware, createStart } from '@tanstack/react-start'
import { setResponseHeaders } from '@tanstack/react-start/server'

import { analyticsHeaders } from '~/lib/analytics/posthog-client'
import { localeMiddleware } from '~/lib/i18n/locale-middleware'
import { csrfMiddleware } from '~/lib/csrf-middleware'
import { resolveApiUrl, servesHttps } from '~/lib/env'
import { buildSecurityHeaders } from '~/lib/security-headers'

// Built once on the server; setResponseHeaders copies each entry, so one instance serves every request.
let securityHeaders: Headers | undefined

// Set before next() so they reach every response, redirects and errors included.
const securityHeadersMiddleware = createMiddleware().server(({ next }) => {
  securityHeaders ??= buildSecurityHeaders(servesHttps())
  setResponseHeaders(securityHeaders)
  return next()
})

const initSentryMiddleware = createMiddleware().server(async ({ next }) => {
  const { initSentryServer } = await import('~/lib/observability/sentry-node')
  initSentryServer()
  return next()
})

const apiTransportMiddleware = createMiddleware().server(async ({ next }) => {
  const { configureWebApiTransport } = await import('~/lib/api/configure-transport')
  configureWebApiTransport()
  return next()
})

// The API sleeps on Render's free plan and wakes slower than a call waits, so a page request wakes it before the first search.
let lastWake = 0
const wakeApiMiddleware = createMiddleware().server(({ next }) => {
  const apiUrl = resolveApiUrl()
  if (apiUrl && Date.now() - lastWake > 60_000) {
    lastWake = Date.now()
    void fetch(`${apiUrl}/health`).catch(() => {})
  }
  return next()
})

// The browser half of every server-function call: `configure-transport` forwards these to the API.
const analyticsHeadersMiddleware = createMiddleware({ type: 'function' }).client(({ next }) =>
  next({ headers: analyticsHeaders() }),
)

export const startInstance = createStart(() => ({
  functionMiddleware: [analyticsHeadersMiddleware],
  requestMiddleware: [
    securityHeadersMiddleware,
    wakeApiMiddleware,
    initSentryMiddleware,
    apiTransportMiddleware,
    localeMiddleware,
    csrfMiddleware,
  ],
}))
