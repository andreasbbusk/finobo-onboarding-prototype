import { createRouter } from '@tanstack/react-router'
import { setupRouterSsrQueryIntegration } from '@tanstack/react-router-ssr-query'

import { createQueryClient } from '~/lib/query/client'
import { parseSearch, stringifySearch } from '~/lib/router/search'
import { routeTree } from './routeTree.gen'

export interface RouterContext {
  queryClient: ReturnType<typeof createQueryClient>
}

export function getRouter() {
  const queryClient = createQueryClient()
  const router = createRouter({
    routeTree,
    context: { queryClient },
    parseSearch,
    stringifySearch,
    scrollRestoration: true,
    defaultPreload: 'intent',
    // Query owns freshness. The router's 30s preload cache would skip the loader.
    defaultPreloadStaleTime: 0,
  })

  setupRouterSsrQueryIntegration({
    router,
    queryClient,
    // The root route already provides this client inside the document shell.
    wrapQueryClient: false,
  })

  return router
}

declare module '@tanstack/react-router' {
  interface Register {
    router: ReturnType<typeof getRouter>
  }
}
