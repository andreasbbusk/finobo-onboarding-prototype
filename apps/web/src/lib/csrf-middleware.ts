import { createCsrfMiddleware } from '@tanstack/react-start'

import { resolveWebAppUrl } from '~/lib/env'

/**
 * Start auto-installs CSRF only when `src/start.ts` is absent. We define
 * `createStart`, so this must be registered on `requestMiddleware`.
 */
export const csrfMiddleware = createCsrfMiddleware({
  filter: (ctx) => ctx.handlerType === 'serverFn',
  origin: (value, ctx) => {
    const requestOrigin = new URL(ctx.request.url).origin
    const publicOrigin = resolveWebAppUrl()
    return value === requestOrigin || publicOrigin === value
  },
})
