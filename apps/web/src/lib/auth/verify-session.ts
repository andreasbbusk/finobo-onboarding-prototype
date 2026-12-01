import { me, type MeResponse } from '@finobo/api-contracts/generated/client'
import { ApiError } from '@finobo/api-contracts/client'
import { redirect } from '@tanstack/react-router'

import { getAccessToken } from '~/lib/auth/session'
import { getOrLoadVerifiedSession } from '~/lib/auth/verify-session-cache'
import { AUTH_ERROR } from '~/features/auth/lib/auth-error-codes'

export async function verifySession(): Promise<MeResponse> {
  return getOrLoadVerifiedSession(loadVerifiedSession)
}

async function loadVerifiedSession(): Promise<MeResponse> {
  const token = getAccessToken()
  if (!token) throw redirect({ to: '/login' })

  try {
    return await me()
  } catch (error) {
    if (error instanceof ApiError) {
      if (error.status === 401) throw redirect({ to: '/login' })
      if (error.status === 429) {
        throw redirect({ to: '/login', search: { error: AUTH_ERROR.RATE_LIMITED } })
      }
      if (error.status === 502) {
        throw redirect({ to: '/login', search: { error: AUTH_ERROR.SERVICE_UNAVAILABLE } })
      }
    }
    throw error
  }
}
