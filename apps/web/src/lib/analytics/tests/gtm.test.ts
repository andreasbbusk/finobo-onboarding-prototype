import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
} from '@tanstack/react-router'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { GtmEvent, gtmBootstrapScript, pushGtmEvent, trackPageViews } from '../gtm'

function runBootstrap(hostname: string) {
  const appended: { src: string }[] = []
  const window = { location: { hostname }, dataLayer: undefined as unknown[] | undefined }
  const document = {
    createElement: () => ({ async: false, src: '' }),
    head: { appendChild: (script: { src: string }) => appended.push(script) },
  }
  new Function('window', 'document', gtmBootstrapScript)(window, document)
  return { dataLayer: window.dataLayer ?? [], appended }
}

function stepsRouter() {
  const rootRoute = createRootRoute()
  const steps = ['/onboarding/address', '/onboarding/purpose'].map((path) =>
    createRoute({ getParentRoute: () => rootRoute, path }),
  )
  const router = createRouter({
    // Node has no window: without these the router treats the test as a server render.
    isServer: false,
    origin: 'http://localhost',
    routeTree: rootRoute.addChildren(steps),
    history: createMemoryHistory({ initialEntries: ['/onboarding/address'] }),
  })
  vi.stubGlobal('window', {
    dataLayer: [],
    get location() {
      return new URL(router.history.location.href, 'https://app.finobo.dk')
    },
  })
  return router
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('gtmBootstrapScript', () => {
  it('sets the consent default before the container loads on an app host', () => {
    const { dataLayer, appended } = runBootstrap('app.beta.finobo.dk')

    expect(Array.from(dataLayer[0] as ArrayLike<unknown>)).toEqual([
      'consent',
      'default',
      expect.objectContaining({ ad_storage: 'denied', analytics_storage: 'denied' }),
    ])
    expect(dataLayer[1]).toMatchObject({ event: 'gtm.js' })
    expect(appended.map((script) => script.src)).toEqual([
      'https://etskrrwe.finobo.dk/gtm.js?id=GTM-PKRGFPB5',
    ])
  })

  it('sets the consent default but loads no container elsewhere', () => {
    const { dataLayer, appended } = runBootstrap('localhost')

    expect(dataLayer).toHaveLength(1)
    expect(appended).toEqual([])
  })
})

describe('trackPageViews', () => {
  it('pushes page_view on mount and on each path change, without the query string', async () => {
    const router = stepsRouter()
    await router.load()

    const stop = trackPageViews(router)
    await router.navigate({ to: '/onboarding/purpose', search: { token: 'secret' } })
    await router.navigate({ to: '/onboarding/purpose' })
    stop()

    const pageViews = window.dataLayer as Record<string, unknown>[]
    expect(pageViews.map((push) => push.page_path)).toEqual([
      '/onboarding/address',
      '/onboarding/purpose',
    ])
    expect(pageViews[1]).toMatchObject({
      event: 'page_view',
      page_url: 'https://app.finobo.dk/onboarding/purpose',
      event_id: expect.any(String),
    })
    expect(pageViews[0]?.event_id).not.toBe(pageViews[1]?.event_id)
  })

  it('counts the landing page once when the first load resolves after mount', async () => {
    const router = stepsRouter()

    // An `ssr: false` route mounts before its first client load, which then reports a path change.
    const stop = trackPageViews(router)
    await router.load()
    stop()

    expect(window.dataLayer).toHaveLength(1)
  })
})

describe('pushGtmEvent', () => {
  it('clears personal data an earlier push set once marketing consent is withdrawn', () => {
    let marketing = true
    vi.stubGlobal('window', {
      dataLayer: [],
      location: { hostname: 'app.finobo.dk' },
      CookieInformation: { getConsentGivenFor: () => marketing },
    })

    pushGtmEvent(GtmEvent.LEAD, { userData: { email: 'a@b.dk' } })
    marketing = false
    pushGtmEvent(GtmEvent.LEAD, { userData: { email: 'a@b.dk' } })

    const [granted, withdrawn] = window.dataLayer as Record<string, unknown>[]
    expect(granted).toMatchObject({ email: 'a@b.dk', user_data: { em: 'a@b.dk' } })
    expect(withdrawn).toMatchObject({ email: null, user_data: null, phone_number: null })
  })
})

describe('GtmEvent', () => {
  // The triggers configured in container GTM-PKRGFPB5. Rename one here only together with its trigger in GTM.
  const GTM_TRIGGER_NAMES = [
    'page_view',
    'find_address',
    'beskriv_ditlaan_laaneberegner',
    'kontaktinfo_laaneberegner',
    'form_page_submitted',
    'boligberegner_gennemført',
    'lead_gf',
  ]

  it('pushes only event names GTM has a trigger for', () => {
    expect(Object.values(GtmEvent).sort()).toEqual([...GTM_TRIGGER_NAMES].sort())
  })
})
