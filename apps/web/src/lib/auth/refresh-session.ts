import { refresh } from '@finobo/api-contracts/generated/client'
import { RefreshResponse } from '@finobo/api-contracts/generated/zod'
import { ApiError } from '@finobo/api-contracts/client'
import { createMiddleware } from '@tanstack/react-start'
import { deleteCookie, getCookie, setCookie } from '@tanstack/react-start/server'

import { servesHttps } from '~/lib/env'

import {
  ACCESS_TOKEN_COOKIE,
  REFRESH_TOKEN_COOKIE,
  REFRESH_TOKEN_COOKIE_MAX_AGE_SECONDS,
} from './cookie-names'
import { isExpiringSoon } from './jwt-exp'

const CAPTURE_COOLDOWN_MS = 60_000

type RefreshFailureReason =
  'refresh_fetch_failed' | 'refresh_response_invalid' | 'refresh_upstream_5xx'

interface CaptureWindow {
  openedAt: number
  suppressed: number
}

const captureWindows = new Map<RefreshFailureReason, CaptureWindow>()

/**
 * `@sentry/node` and `./access-token-override` reach Node builtins, so both are
 * imported lazily: `src/start.ts` registers this middleware and is isomorphic,
 * meaning top-level imports here would also be evaluated in the browser.
 */
async function captureRefreshFailure(
  reason: RefreshFailureReason,
  error: unknown,
  status?: number,
): Promise<void> {
  const now = Date.now()
  const previous = captureWindows.get(reason)

  if (previous && now - previous.openedAt < CAPTURE_COOLDOWN_MS) {
    previous.suppressed += 1
    return
  }
  captureWindows.set(reason, { openedAt: now, suppressed: 0 })

  const Sentry = await import('@sentry/node')
  Sentry.captureException(error, {
    tags: {
      route: 'middleware:refresh',
      reason,
      ...(status !== undefined && { status: String(status) }),
    },
    ...(previous?.suppressed && {
      contexts: { refresh: { suppressedSinceLastEvent: previous.suppressed } },
    }),
  })
}

const sessionCookieOptions = {
  httpOnly: true,
  secure: servesHttps(),
  sameSite: 'lax' as const,
  path: '/',
}

export const refreshSessionMiddleware = createMiddleware().server(async ({ next }) => {
  const accessToken = getCookie(ACCESS_TOKEN_COOKIE)
  const refreshToken = getCookie(REFRESH_TOKEN_COOKIE)

  if (!refreshToken || (accessToken && !isExpiringSoon(accessToken))) {
    return next()
  }

  const { runWithAccessToken } = await import('./access-token-override')

  try {
    const { session } = RefreshResponse.parse(await refresh({ refreshToken }))
    setCookie(ACCESS_TOKEN_COOKIE, session.accessToken, sessionCookieOptions)
    setCookie(REFRESH_TOKEN_COOKIE, session.refreshToken, {
      ...sessionCookieOptions,
      maxAge: REFRESH_TOKEN_COOKIE_MAX_AGE_SECONDS,
    })
    return runWithAccessToken(session.accessToken, () => next())
  } catch (error) {
    if (error instanceof ApiError) {
      if (error.status >= 500) {
        await captureRefreshFailure('refresh_upstream_5xx', error, error.status)
      }
      deleteCookie(ACCESS_TOKEN_COOKIE, { path: '/' })
      deleteCookie(REFRESH_TOKEN_COOKIE, { path: '/' })
      return runWithAccessToken(null, () => next())
    }

    if (error instanceof Error && error.name === 'ZodError') {
      await captureRefreshFailure('refresh_response_invalid', error)
      return next()
    }

    await captureRefreshFailure('refresh_fetch_failed', error)
    return next()
  }
})
