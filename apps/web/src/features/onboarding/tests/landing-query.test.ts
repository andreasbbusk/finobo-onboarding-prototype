import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
} from '@tanstack/react-router'
import { describe, expect, it } from 'vitest'

import { parseSearch, stringifySearch } from '~/lib/router/search'

import { redirectToFirstStep, requireStepPrerequisites } from '../lib/steps'

const LANDING_QUERY = '?utm_source=google&utm_medium=cpc&gclid=123&fbclid=abc&np-ref=partner'

// The onboarding layout and index redirects on a test-only tree: the file routes need the generated tree.
function onboardingRouter(initialEntry: string) {
  const rootRoute = createRootRoute()
  const onboarding = createRoute({
    getParentRoute: () => rootRoute,
    path: '/onboarding',
    beforeLoad: ({ location }) => requireStepPrerequisites(location.pathname),
  })
  const index = createRoute({
    getParentRoute: () => onboarding,
    path: '/',
    beforeLoad: redirectToFirstStep,
  })
  const steps = ['address', 'purpose'].map((path) =>
    createRoute({ getParentRoute: () => onboarding, path }),
  )
  return createRouter({
    // Node has no window: without these the router treats the test as a server render and never commits a navigation.
    isServer: false,
    origin: 'https://app.finobo.dk',
    parseSearch,
    stringifySearch,
    routeTree: rootRoute.addChildren([onboarding.addChildren([index, ...steps])]),
    history: createMemoryHistory({ initialEntries: [initialEntry] }),
  })
}

describe('onboarding landing redirects', () => {
  it('keep the campaign query when /onboarding starts the first step', async () => {
    const router = onboardingRouter(`/onboarding${LANDING_QUERY}`)
    await router.load()

    expect(router.state.location.pathname).toBe('/onboarding/address')
    expect(router.state.location.searchStr).toBe(LANDING_QUERY)
  })

  it('keep the campaign query when a deep link is sent back to a missing step', async () => {
    const router = onboardingRouter(`/onboarding/purpose${LANDING_QUERY}`)
    await router.load()

    expect(router.state.location.pathname).toBe('/onboarding/address')
    expect(router.state.location.searchStr).toBe(LANDING_QUERY)
    // Replaced, not pushed: Back leaves onboarding instead of bouncing into the redirect again.
    expect(router.history.length).toBe(1)
  })
})
