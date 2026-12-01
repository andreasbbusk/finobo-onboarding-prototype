import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import {
  readLandingAttribution,
  readVisit,
  registerFirstTouch,
  withAttributionCookies,
} from '../attribution'

const registerCampaign = vi.hoisted(() => vi.fn())
vi.mock('../posthog-client', () => ({ analyticsDistinctId: () => 'ph-1', registerCampaign }))

let consent: Record<string, boolean | undefined>

beforeEach(() => {
  consent = {}
  vi.stubGlobal('window', {
    location: { hostname: 'app.finobo.dk', href: 'https://app.finobo.dk/onboarding/contact' },
    CookieInformation: { getConsentGivenFor: (category: string) => consent[category] },
  })
  vi.stubGlobal('navigator', { userAgent: 'Mozilla/5.0' })
  vi.stubGlobal('document', {
    cookie:
      '_ga=GA1.1.1; _ga_PK2HK1D1XV=GS1.1.2; _fbp=fb.1; _fbc=fb.c; _gcl_au=1.1; _ttp=tt; li_fat_id=cookie-li; fnb_np_attr=partner%20x; hubspotutk=hs1; other=1',
  })
})

afterEach(() => vi.unstubAllGlobals())

describe('readLandingAttribution', () => {
  it('reads the campaign and click ids with the landing page', () => {
    const href =
      'https://app.finobo.dk/onboarding?utm_source=google&utm_medium=cpc&utm_campaign=refi&utm_term=lan&utm_content=a&gclid=g1&fbclid=f1&ttclid=t1&li_fat_id=l1'
    expect(readLandingAttribution(href)).toEqual({
      utmSource: 'google',
      utmMedium: 'cpc',
      utmCampaign: 'refi',
      utmTerm: 'lan',
      utmContent: 'a',
      gclid: 'g1',
      fbclid: 'f1',
      ttclid: 't1',
      liFatId: 'l1',
      landingPage: href,
    })
  })

  it('is null without a campaign parameter', () => {
    expect(readLandingAttribution('https://app.finobo.dk/onboarding?step=1')).toBeNull()
    expect(readLandingAttribution('https://app.finobo.dk/onboarding?utm_source=%20')).toBeNull()
  })

  it('drops a value the API would refuse, keeping the rest', () => {
    const href = `https://app.finobo.dk/onboarding?utm_source=google&gclid=${'x'.repeat(256)}`
    expect(readLandingAttribution(href)).toEqual({ utmSource: 'google', landingPage: href })
  })

  it('drops a landing page over the length limit', () => {
    const href = `https://app.finobo.dk/onboarding?utm_source=google&pad=${'x'.repeat(2000)}`
    expect(readLandingAttribution(href)).toEqual({ utmSource: 'google' })
  })
})

describe('registerFirstTouch', () => {
  it('registers the campaign under the URL parameter names, without the landing page', () => {
    const href =
      'https://app.finobo.dk/onboarding?utm_source=google&utm_campaign=refi&gclid=g1&li_fat_id=l1'
    registerFirstTouch(readLandingAttribution(href) ?? {})
    expect(registerCampaign).toHaveBeenCalledWith({
      utm_source: 'google',
      utm_campaign: 'refi',
      gclid: 'g1',
      li_fat_id: 'l1',
    })
  })
})

describe('withAttributionCookies', () => {
  it('reads no cookie without consent', () => {
    expect(withAttributionCookies({ utmSource: 'google' })).toEqual({ utmSource: 'google' })
  })

  it('reads the statistics cookies under statistics consent only', () => {
    consent = { cookie_cat_statistic: true }
    expect(withAttributionCookies({})).toEqual({ ga: 'GA1.1.1', gaSession: 'GS1.1.2' })
  })

  it('reads the marketing cookies under marketing consent, with the URL click id winning', () => {
    consent = { cookie_cat_marketing: true }
    expect(withAttributionCookies({ liFatId: 'url-li' })).toEqual({
      fbp: 'fb.1',
      fbc: 'fb.c',
      gclAu: '1.1',
      ttp: 'tt',
      liFatId: 'url-li',
      npPartnershipAttr: 'partner x',
      hutk: 'hs1',
    })
  })
})

describe('readVisit', () => {
  it('sends the page and consents, and no PostHog id without statistics consent', () => {
    consent = { cookie_cat_marketing: true, cookie_cat_statistic: false }
    expect(readVisit()).toEqual({
      cookieConsentMarketing: true,
      cookieConsentStatistics: false,
      pageLocation: 'https://app.finobo.dk/onboarding/contact',
      userAgent: 'Mozilla/5.0',
    })
  })

  it('adds the PostHog id under statistics consent', () => {
    consent = { cookie_cat_statistic: true }
    expect(readVisit()).toMatchObject({
      cookieConsentMarketing: false,
      cookieConsentStatistics: true,
      posthogDistinctId: 'ph-1',
    })
  })
})
