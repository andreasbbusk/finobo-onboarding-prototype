import { beforeEach, describe, expect, it, vi } from 'vitest'

const posthog = vi.hoisted(() => {
  let optedOut = false
  return {
    init: vi.fn(),
    capture: vi.fn(),
    identify: vi.fn(),
    register: vi.fn(),
    register_for_session: vi.fn(),
    // Like the SDK, reset() clears a stored opt-out.
    reset: vi.fn(() => {
      optedOut = false
    }),
    opt_out_capturing: vi.fn(() => {
      optedOut = true
    }),
    opt_in_capturing: vi.fn(() => {
      optedOut = false
    }),
    has_opted_out_capturing: vi.fn(() => optedOut),
    get_distinct_id: vi.fn(() => 'ph-1'),
    get_session_id: vi.fn(() => 'session-1'),
    getFeatureFlag: vi.fn(),
    clearOptOut: () => {
      optedOut = false
    },
  }
})

vi.mock('posthog-js', () => ({ default: posthog }))
vi.mock('~/lib/env', () => ({ clientEnv: { VITE_POSTHOG_PROJECT_TOKEN: 'phc_test' } }))

let statistics: boolean | undefined

function choose(answer: boolean) {
  statistics = answer
  window.dispatchEvent(new Event('CookieInformationConsentGiven'))
}

async function load() {
  vi.resetModules()
  const client = await import('../posthog-client')
  const experiment = await import('../experiment')
  const { initPostHog } = await import('../posthog-init')
  return { client, experiment, initPostHog }
}

beforeEach(() => {
  vi.clearAllMocks()
  posthog.clearOptOut()
  statistics = undefined
  const target = new EventTarget()
  vi.stubGlobal('window', {
    addEventListener: target.addEventListener.bind(target),
    removeEventListener: target.removeEventListener.bind(target),
    dispatchEvent: target.dispatchEvent.bind(target),
    location: {
      hostname: 'app.finobo.dk',
      href: 'https://app.finobo.dk/onboarding/address',
    },
    CookieInformation: { getConsentGivenFor: () => statistics },
  })
  vi.stubGlobal('document', { title: 'Finobo' })
})

describe('PostHog consent gate', () => {
  it('loads nothing while undecided and flushes the queue with its timestamp on a grant', async () => {
    const { client, initPostHog } = await load()
    initPostHog()
    client.captureEvent('calculator_step_completed')
    client.identifyUser('user-1')

    expect(posthog.init).not.toHaveBeenCalled()
    expect(posthog.capture).not.toHaveBeenCalled()

    choose(true)

    expect(posthog.init).toHaveBeenCalledOnce()
    expect(posthog.capture).toHaveBeenCalledWith('calculator_step_completed', undefined, {
      timestamp: expect.any(Date),
    })
    expect(posthog.identify).toHaveBeenCalledWith('user-1', undefined)
  })

  it('drops the queue and never loads on a decline', async () => {
    const { client, initPostHog } = await load()
    initPostHog()
    client.captureEvent('calculator_step_completed')

    choose(false)
    client.captureEvent('auth_logged_out')

    expect(posthog.init).not.toHaveBeenCalled()
    expect(posthog.capture).not.toHaveBeenCalled()
  })

  it('only opts out on a later decline, then resets and opts back in with a pageview', async () => {
    statistics = true
    const { client, initPostHog } = await load()
    initPostHog()

    choose(false)
    expect(posthog.opt_out_capturing).toHaveBeenCalledOnce()
    // reset() would reload flags, a request after the decline.
    expect(posthog.reset).not.toHaveBeenCalled()
    expect(posthog.has_opted_out_capturing()).toBe(true)

    choose(true)
    expect(posthog.init).toHaveBeenCalledOnce()
    expect(posthog.reset).toHaveBeenCalledWith(true)
    expect(posthog.reset.mock.invocationCallOrder[0]).toBeLessThan(
      posthog.opt_in_capturing.mock.invocationCallOrder[0] ?? 0,
    )
    expect(posthog.opt_in_capturing).toHaveBeenCalledWith({ captureEventName: false })
    // reset() wipes super properties, so the environment is registered again.
    expect(posthog.register).toHaveBeenCalledWith({ environment: 'production' })
    expect(posthog.capture).toHaveBeenCalledWith('$pageview', { title: 'Finobo' })

    client.captureEvent('calculator_step_completed')
    expect(posthog.capture).toHaveBeenCalledWith('calculator_step_completed', undefined, {
      timestamp: expect.any(Date),
    })
  })

  it('leaves the landing pageview to the SDK when an earlier visit opted out', async () => {
    statistics = true
    posthog.opt_out_capturing()
    const { initPostHog } = await load()
    initPostHog()

    expect(posthog.opt_in_capturing).toHaveBeenCalledWith({ captureEventName: false })
    expect(posthog.capture.mock.calls.flat()).not.toContain('$pageview')
  })

  it('registers the environment before the first pageview', async () => {
    statistics = true
    const { initPostHog } = await load()
    initPostHog()

    const config = posthog.init.mock.calls[0]?.[1] as { loaded: () => void }
    config.loaded()
    expect(posthog.register).toHaveBeenCalledWith({ environment: 'production' })
  })

  it('masks inputs and ph-no-capture text in replays', async () => {
    statistics = true
    const { initPostHog } = await load()
    initPostHog()

    expect(posthog.init.mock.calls[0]?.[1]).toMatchObject({
      session_recording: {
        maskAllInputs: true,
        maskTextSelector: '.ph-no-capture',
        blockClass: 'rr-block',
      },
    })
  })

  const v4Bootstrap = { distinctID: 'v4-id', featureFlags: { 'platform-onboarding': 'test' } }

  async function loadRedirected() {
    const loaded = await load()
    loaded.experiment.takeRedirectAssignment(
      'https://app.finobo.dk/onboarding?ph_distinct_id=v4-id&ph_variant=test',
    )
    return loaded
  }

  it('starts with the redirect assignment and reads the flag once, only after consent', async () => {
    const { initPostHog } = await loadRedirected()
    initPostHog()
    expect(posthog.getFeatureFlag).not.toHaveBeenCalled()

    choose(true)
    expect(posthog.init).toHaveBeenCalledWith(
      'phc_test',
      expect.objectContaining({ bootstrap: v4Bootstrap }),
    )
    expect(posthog.getFeatureFlag).toHaveBeenCalledExactlyOnceWith('platform-onboarding')

    // A repeated grant changes nothing, so it sends no second exposure.
    choose(true)
    expect(posthog.getFeatureFlag).toHaveBeenCalledOnce()
  })

  it('reads the assignment itself when it starts before the onboarding route loads', async () => {
    statistics = true
    window.location.href = 'https://app.finobo.dk/onboarding?ph_distinct_id=v4-id&ph_variant=test'
    const { initPostHog } = await load()
    initPostHog()

    expect(posthog.init).toHaveBeenCalledWith(
      'phc_test',
      expect.objectContaining({ bootstrap: v4Bootstrap }),
    )
    expect(posthog.getFeatureFlag).toHaveBeenCalledExactlyOnceWith('platform-onboarding')
  })

  it('keeps v4 id and exposes again when consent is withdrawn and given back', async () => {
    statistics = true
    const { initPostHog } = await loadRedirected()
    initPostHog()

    choose(false)
    choose(true)
    expect(posthog.reset).toHaveBeenCalledExactlyOnceWith({
      resetDeviceID: true,
      bootstrap: v4Bootstrap,
    })
    expect(posthog.getFeatureFlag).toHaveBeenCalledTimes(2)
    expect(posthog.reset.mock.invocationCallOrder[0]).toBeLessThan(
      posthog.getFeatureFlag.mock.invocationCallOrder[1] ?? 0,
    )
  })

  it('leaves a direct visit out of the experiment', async () => {
    statistics = true
    const { initPostHog } = await load()
    initPostHog()

    expect(posthog.init.mock.calls[0]?.[1]).not.toHaveProperty('bootstrap')
    expect(posthog.getFeatureFlag).not.toHaveBeenCalled()
  })

  it('hands the API a distinct id and session id only while statistics consent is granted', async () => {
    const { client, initPostHog } = await load()
    initPostHog()
    expect(client.analyticsHeaders()).toEqual({})

    choose(true)
    expect(client.analyticsHeaders()).toEqual({
      'x-finobo-posthog-distinct-id': 'ph-1',
      'x-finobo-posthog-session-id': 'session-1',
    })

    choose(false)
    expect(client.analyticsHeaders()).toEqual({})
  })

  it('reports a host outside the app as local', async () => {
    vi.stubGlobal('window', { location: { hostname: 'localhost' } })
    const { client } = await load()

    client.registerSuperProperties()
    expect(posthog.register).toHaveBeenCalledWith({ environment: 'local' })
  })

  it('registers a campaign kept before consent at init, and one kept while capturing at once', async () => {
    const { client, initPostHog } = await load()
    initPostHog()
    client.registerCampaign({ utm_source: 'google' })
    expect(posthog.register_for_session).not.toHaveBeenCalled()

    choose(true)
    posthog.init.mock.calls[0]?.[1]?.loaded?.()
    expect(posthog.register).toHaveBeenCalledWith({ environment: 'production' })
    expect(posthog.register_for_session).toHaveBeenCalledWith({ utm_source: 'google' })

    client.registerCampaign({ utm_source: 'meta' })
    expect(posthog.register_for_session).toHaveBeenLastCalledWith({ utm_source: 'meta' })
  })

  it('registers the campaign again after a sign-out reset', async () => {
    statistics = true
    const { client, initPostHog } = await load()
    initPostHog()
    client.registerCampaign({ utm_source: 'google' })

    posthog.register_for_session.mockClear()
    client.resetAnalytics()
    expect(posthog.register).toHaveBeenLastCalledWith({ environment: 'production' })
    expect(posthog.register_for_session).toHaveBeenCalledWith({ utm_source: 'google' })
  })

  it('registers the environment again after a sign-out reset', async () => {
    statistics = true
    const { client, initPostHog } = await load()
    initPostHog()

    client.resetAnalytics()
    expect(posthog.reset).toHaveBeenCalledOnce()
    expect(posthog.register).toHaveBeenCalledWith({ environment: 'production' })
    expect(posthog.reset.mock.invocationCallOrder[0]).toBeLessThan(
      posthog.register.mock.invocationCallOrder[0] ?? 0,
    )
  })
})

describe('staging consent', () => {
  function onStaging(search: string) {
    window.location.hostname = 'app.beta.finobo.dk'
    Object.assign(window.location, { search })
  }

  it('starts PostHog and keeps marketing denied without an answer from Cookie Information', async () => {
    onStaging('')
    const { initPostHog } = await load()
    const { hasMarketingConsent } = await import('../cookie-information')
    initPostHog()

    expect(posthog.init).toHaveBeenCalledOnce()
    expect(hasMarketingConsent()).toBe(false)
  })

  it('follows the landing URL: statistics off, marketing on', async () => {
    onStaging('?consent_statistics=false&consent_marketing=true')
    const { initPostHog } = await load()
    const { hasMarketingConsent } = await import('../cookie-information')
    initPostHog()
    // A route that strips the query string does not change the answer.
    Object.assign(window.location, { search: '' })

    expect(posthog.init).not.toHaveBeenCalled()
    expect(hasMarketingConsent()).toBe(true)
  })
})
