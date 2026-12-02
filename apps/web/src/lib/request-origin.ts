import { createIsomorphicFn } from '@tanstack/react-start'

import { resolveWebAppUrl } from '~/lib/env'

export function getRedirectOrigin(): string {
  const webAppUrl = resolveWebAppUrl()
  if (!webAppUrl) {
    throw new Error('WEB_APP_URL environment variable is required')
  }
  return webAppUrl
}

// WEB_APP_URL is the public origin, so both sides agree and absolute URLs (og:image) need no request.
export const getPublicOrigin = createIsomorphicFn()
  .server(getRedirectOrigin)
  .client(() => window.location.origin)
