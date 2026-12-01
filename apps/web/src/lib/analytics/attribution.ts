import type { Attribution, Visit } from '@finobo/api-contracts/generated/client'
import {
  Attribution as AttributionSchema,
  Visit as VisitSchema,
} from '@finobo/api-contracts/generated/zod'

import { hasMarketingConsent, readStatisticsDecision } from './cookie-information'
import { analyticsDistinctId, registerCampaign } from './posthog-client'

/** The landing URL's campaign parameters, by the contract field each one fills. */
const URL_PARAMS = {
  utm_source: 'utmSource',
  utm_medium: 'utmMedium',
  utm_campaign: 'utmCampaign',
  utm_term: 'utmTerm',
  utm_content: 'utmContent',
  gclid: 'gclid',
  fbclid: 'fbclid',
  ttclid: 'ttclid',
  li_fat_id: 'liFatId',
} as const satisfies Record<string, keyof Attribution>

/** `_ga_` plus the GA4 measurement id without its `G-`, as v4 reads it. */
const STATISTICS_COOKIES = {
  _ga: 'ga',
  _ga_PK2HK1D1XV: 'gaSession',
} as const satisfies Record<string, keyof Attribution>

const MARKETING_COOKIES = {
  _fbp: 'fbp',
  _fbc: 'fbc',
  _gcl_au: 'gclAu',
  _ttp: 'ttp',
  li_fat_id: 'liFatId',
  fnb_np_attr: 'npPartnershipAttr',
  hubspotutk: 'hutk',
} as const satisfies Record<string, keyof Attribution>

// The API refuses the whole request over one field, so a value it would refuse is dropped instead.
function keep(attribution: Attribution, field: keyof Attribution, value: string | undefined) {
  const trimmed = value?.trim()
  if (trimmed && AttributionSchema.shape[field].safeParse(trimmed).success) {
    attribution[field] = trimmed
  }
}

/**
 * The campaign the visitor landed with, or null when the URL carries none. Ported from v4
 * `parseUtmParams.ts`.
 */
export function readLandingAttribution(href: string): Attribution | null {
  const params = new URL(href).searchParams
  const attribution: Attribution = {}
  for (const [param, field] of Object.entries(URL_PARAMS))
    keep(attribution, field, params.get(param) ?? undefined)
  if (Object.keys(attribution).length === 0) return null
  keep(attribution, 'landingPage', href)
  return attribution
}

/**
 * Registers the first-touch campaign as PostHog super properties, under the URL parameter names
 * posthog-js and v4 use. Click ids go with statistics consent, as on v4.
 */
export function registerFirstTouch(attribution: Attribution): void {
  const properties: Record<string, string> = {}
  for (const [param, field] of Object.entries(URL_PARAMS)) {
    const value = attribution[field]
    if (value) properties[param] = value
  }
  registerCampaign(properties)
}

function readCookies(): Map<string, string> {
  const cookies = new Map<string, string>()
  for (const part of document.cookie.split(';')) {
    const at = part.indexOf('=')
    if (at < 0) continue
    const value = part.slice(at + 1).trim()
    try {
      cookies.set(part.slice(0, at).trim(), decodeURIComponent(value))
    } catch {
      cookies.set(part.slice(0, at).trim(), value)
    }
  }
  return cookies
}

/**
 * The landing campaign plus the tracking cookies the visitor's consent covers, read now since consent
 * can change after landing. A URL value wins over its cookie. Ported from v4 `attributionCookies.ts`.
 */
export function withAttributionCookies(landing: Attribution): Attribution {
  const cookies = readCookies()
  const attribution: Attribution = {}
  const read = (names: Record<string, keyof Attribution>) => {
    for (const [name, field] of Object.entries(names)) keep(attribution, field, cookies.get(name))
  }
  if (readStatisticsDecision() === 'granted') read(STATISTICS_COOKIES)
  if (hasMarketingConsent()) read(MARKETING_COOKIES)
  return { ...attribution, ...landing }
}

/** The visit a lead is sent from. Ported from v4 `buildAttributionSubmitFields.ts`. */
export function readVisit(): Visit {
  const statistics = readStatisticsDecision() === 'granted'
  const visit: Visit = {
    cookieConsentMarketing: hasMarketingConsent(),
    cookieConsentStatistics: statistics,
  }
  const optional = {
    pageLocation: window.location.href,
    // The server function's own request carries the web tier's user agent, not the visitor's.
    userAgent: navigator.userAgent,
    posthogDistinctId: statistics ? analyticsDistinctId() : undefined,
  }
  for (const [field, value] of Object.entries(optional) as [keyof typeof optional, string?][]) {
    if (value && VisitSchema.shape[field].safeParse(value).success) visit[field] = value
  }
  return visit
}
