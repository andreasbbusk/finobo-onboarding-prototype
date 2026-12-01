import { me } from '@finobo/api-contracts/generated/client'
import { ApiError } from '@finobo/api-contracts/client'
import { redirect } from '@tanstack/react-router'

import { getAccessToken } from '~/lib/auth/session'

export async function redirectIfAuthenticated(): Promise<void> {
  const token = getAccessToken()
  if (!token) return

  try {
    await me()
  } catch (error) {
    if (error instanceof ApiError) return
    throw error
  }

  throw redirect({ to: '/dashboard' })
}

// Unlike /login, any failure but a 401 goes to /dashboard, whose guard reports it.
export async function redirectUnlessSignedOut(): Promise<void> {
  if (!getAccessToken()) return

  try {
    await me()
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) return
  }

  throw redirect({ to: '/dashboard' })
}
