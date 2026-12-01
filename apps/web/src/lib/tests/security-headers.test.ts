import { describe, expect, it } from 'vitest'

import { buildSecurityHeaders } from '../security-headers'

function directive(csp: string, name: string): string[] {
  const found = csp.split('; ').find((part) => part.startsWith(`${name} `))
  return found ? found.split(' ').slice(1) : []
}

describe('buildSecurityHeaders', () => {
  const production = buildSecurityHeaders(true)
  const csp = production.get('Content-Security-Policy') ?? ''

  it('sets the v4 headers', () => {
    expect(production.get('X-Content-Type-Options')).toBe('nosniff')
    expect(production.get('Referrer-Policy')).toBe('strict-origin-when-cross-origin')
    expect(production.get('Strict-Transport-Security')).toBe(
      'max-age=31536000; includeSubDomains; preload',
    )
    expect(production.get('Permissions-Policy')).toContain('camera=()')
  })

  it('lets only finobo.dk frame the app', () => {
    expect(directive(csp, 'frame-ancestors')).toEqual([
      "'self'",
      'https://finobo.dk',
      'https://*.finobo.dk',
    ])
  })

  it('allows the GTM loader, server container, PostHog proxy, Nordpar and the TrustBox', () => {
    expect(directive(csp, 'script-src')).toEqual(
      expect.arrayContaining([
        "'unsafe-eval'",
        "'unsafe-inline'",
        'https://finobo.dk',
        'https://*.finobo.dk',
        'https://cdn.nordpar.com',
        'https://widget.trustpilot.com',
        'https://policy.app.cookieinformation.com',
        'https://*.posthog.com',
      ]),
    )
    expect(directive(csp, 'frame-src')).toContain('https://widget.trustpilot.com')
    expect(directive(csp, 'connect-src')).toEqual(
      expect.arrayContaining(['https://*.finobo.dk', 'https://*.ingest.de.sentry.io']),
    )
  })

  it('drops the hosts only server-side conversions needed', () => {
    expect(csp).not.toContain('capi-automation')
    expect(csp).not.toContain('on.aws')
    expect(csp).not.toContain('run.app')
  })

  it('leaves HSTS and upgrade-insecure-requests out of development', () => {
    const development = buildSecurityHeaders(false)
    expect(development.has('Strict-Transport-Security')).toBe(false)
    expect(development.get('Content-Security-Policy')).not.toContain('upgrade-insecure-requests')
    expect(csp).toContain('upgrade-insecure-requests')
  })
})
