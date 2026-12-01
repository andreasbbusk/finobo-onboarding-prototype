import {
  acceptHouseholdInvite,
  resolveHouseholdInvite,
} from '@finobo/api-contracts/generated/client'
import { AcceptInviteRequest } from '@finobo/api-contracts/generated/zod'
import { ApiError } from '@finobo/api-contracts/client'
import { redirect } from '@tanstack/react-router'
import { createServerFn } from '@tanstack/react-start'
import { z } from 'zod'

import { type MutationResult, mapApiError } from '~/lib/api/action-result'
import { getAccessToken } from '~/lib/auth/session'

import { HOUSEHOLD_INVITE_ERROR, type HouseholdInviteErrorCode } from './lib/errors'

export const acceptInvite = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => AcceptInviteRequest.parse(raw))
  .handler(async ({ data }): Promise<MutationResult<HouseholdInviteErrorCode>> => {
    // Not verifySession(): a missing token must return to this invite after login.
    // verifySession sends that caller to /login with no return path. The API is the 401 backstop.
    if (!getAccessToken()) {
      throw redirect({ to: '/login', search: { redirect: inviteReturnPath(data.token) } })
    }

    try {
      await acceptHouseholdInvite(data)
      return { error: null }
    } catch (error) {
      if (!(error instanceof ApiError)) throw error
      return {
        error: mapApiError(error, HOUSEHOLD_INVITE_ERROR.GENERIC, {
          unauthorized: HOUSEHOLD_INVITE_ERROR.SESSION_EXPIRED,
        }),
      }
    }
  })

/**
 * Live invite → login or signup. Dead or unknown token → stay on the landing page.
 * A visitor who already has a session stays here to accept.
 */
export const routeInviteVisitor = createServerFn({ method: 'GET' })
  .validator((raw: unknown) => z.object({ token: z.string().min(1) }).parse(raw))
  .handler(async ({ data }): Promise<{ ok: true } | { ok: false }> => {
    try {
      const landing = await resolveHouseholdInvite({ token: data.token })
      if (getAccessToken()) return { ok: true }
      throw redirect({
        to: inviteVisitorAuthPath(landing.has_login),
        search: { redirect: inviteReturnPath(data.token) },
      })
    } catch (error) {
      if (error instanceof ApiError) return { ok: false }
      throw error
    }
  })

function inviteVisitorAuthPath(hasLogin: boolean): '/login' | '/signup' {
  return hasLogin ? '/login' : '/signup'
}

/** Built from the token rather than `location.href`, which includes an origin `sanitizeInternalPath` would reject. */
function inviteReturnPath(token: string): string {
  return `/household/invite?token=${encodeURIComponent(token)}`
}
