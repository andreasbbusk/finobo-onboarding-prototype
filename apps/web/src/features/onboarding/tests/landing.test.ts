import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
} from '@tanstack/react-router'
import { describe, expect, it, vi } from 'vitest'

import { redirectAssignment } from '~/lib/analytics/experiment'

import { keepLanding } from '../lib/landing'
import { useOnboardingStore } from '../onboarding.store'

const registerCampaign = vi.hoisted(() => vi.fn())
vi.mock('~/lib/analytics/posthog-client', async (importOriginal) => ({
  ...(await importOriginal<typeof import('~/lib/analytics/posthog-client')>()),
  registerCampaign,
}))

const ORIGIN = 'https://app.finobo.dk'

// The onboarding route's beforeLoad, on a test-only tree: the route itself reads window.location.
function landingRouter(initialEntry: string) {
  const rootRoute = createRootRoute()
  const onboarding = createRoute({
    getParentRoute: () => rootRoute,
    path: '/onboarding/address',
    beforeLoad: ({ location }) => keepLanding(ORIGIN + location.href),
  })
  return createRouter({
    // Node has no window: without these the router treats the test as a server render and never commits a navigation.
    isServer: false,
    origin: ORIGIN,
    routeTree: rootRoute.addChildren([onboarding]),
    history: createMemoryHistory({ initialEntries: [initialEntry] }),
  })
}

describe('keepLanding', () => {
  it('takes v4 assignment out of the URL and the landing page, and keeps the campaign', async () => {
    const router = landingRouter(
      '/onboarding/address?utm_source=google&ph_distinct_id=v4-id&ph_variant=test',
    )
    await router.load()

    expect(router.state.location.pathname).toBe('/onboarding/address')
    expect(router.state.location.searchStr).toBe('?utm_source=google')
    // Replaced, not pushed: Back must not return to the URL with the id.
    expect(router.history.length).toBe(1)
    expect(redirectAssignment()).toEqual({ distinctId: 'v4-id', variant: 'test' })
    expect(useOnboardingStore.getState().attribution).toEqual({
      utmSource: 'google',
      landingPage: `${ORIGIN}/onboarding/address?utm_source=google`,
    })
  })

  // A sign-out reset clears PostHog's super properties, so a later load puts the stored campaign back.
  it('registers the stored campaign again on a later load without one in the URL', async () => {
    useOnboardingStore.setState({ attribution: { utmSource: 'google' } })
    registerCampaign.mockClear()

    await landingRouter('/onboarding/address').load()

    expect(registerCampaign).toHaveBeenCalledWith({ utm_source: 'google' })
    expect(useOnboardingStore.getState().attribution).toEqual({ utmSource: 'google' })
  })
})
