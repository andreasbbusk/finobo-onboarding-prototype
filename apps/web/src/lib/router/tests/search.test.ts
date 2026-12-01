import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
} from '@tanstack/react-router'
import { describe, expect, it } from 'vitest'
import { z } from 'zod'

import { getRouter } from '~/router'
import { parseSearch, stringifySearch } from '../search'

function utmRouter(initialEntry: string) {
  const rootRoute = createRootRoute()
  const landing = createRoute({
    getParentRoute: () => rootRoute,
    path: '/x',
    validateSearch: z.object({ utm_content: z.string(), utm_term: z.string() }),
  })
  return createRouter({
    // Node has no window: without these the router treats the test as a server render and never commits a navigation.
    isServer: false,
    origin: 'http://localhost',
    parseSearch,
    stringifySearch,
    routeTree: rootRoute.addChildren([landing]),
    history: createMemoryHistory({ initialEntries: [initialEntry] }),
  })
}

describe('router search params', () => {
  it('keeps numeric and boolean looking values as strings', async () => {
    const router = utmRouter('/x?utm_content=123&utm_term=true')
    await router.load()

    expect(router.state.location.search).toEqual({ utm_content: '123', utm_term: 'true' })
  })

  it('writes string values without quotes', async () => {
    const router = utmRouter('/x?utm_content=1&utm_term=false')
    await router.load()
    // The generated route tree does not know the test-only /x route, so the typed options are cast.
    await router.navigate({ to: '/x', search: { utm_term: 'true', utm_content: '123' } } as never)

    expect(router.state.location.searchStr).toBe('?utm_term=true&utm_content=123')
  })

  it('is wired into the app router', () => {
    const { options } = getRouter()

    expect(options.parseSearch).toBe(parseSearch)
    expect(options.stringifySearch).toBe(stringifySearch)
  })
})
