import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
} from '@tanstack/react-router'
import { describe, expect, it } from 'vitest'

import { contactSearchSchema } from '../components/steps/contact/contact-view'
import { popBack } from '../lib/pop-back'

function contactRouter() {
  const rootRoute = createRootRoute()
  const contact = createRoute({
    getParentRoute: () => rootRoute,
    path: '/onboarding/contact',
    validateSearch: contactSearchSchema,
  })
  const router = createRouter({
    // Node has no window: without these the router treats the test as a server render and never commits a navigation.
    isServer: false,
    origin: 'http://localhost',
    routeTree: rootRoute.addChildren([contact]),
    history: createMemoryHistory({ initialEntries: ['/start'] }),
  })
  // What <RouterProvider> does when mounted: a history change, such as Back, loads the new location.
  router.history.subscribe(() => void router.load())
  return router
}

describe('popBack', () => {
  it('leaves one entry per view after name → phone → back', async () => {
    const router = contactRouter()
    await router.load()
    await router.navigate({ to: '/onboarding/contact' })
    await router.navigate({ to: '/onboarding/contact', search: { view: 'phone' } })

    await popBack(router, router.state.location.state.__TSR_index !== 0, () =>
      Promise.reject(new Error('no pop')),
    )

    expect(router.state.location.search).toEqual({})
    // The phone entry is gone: one more Back leaves the step instead of landing on the same view.
    router.history.back()
    expect(router.history.location.pathname).toBe('/start')
  })

  it('replaces when there is nothing to pop', async () => {
    const router = contactRouter()
    await router.load()
    let replaced = false

    await popBack(router, false, async () => {
      replaced = true
    })

    expect(replaced).toBe(true)
  })
})
