import { updatePassword as updateAccountPassword } from '@finobo/api-contracts/generated/client'
import { updatePasswordFailureDetailsSchema } from '@finobo/api-contracts/shared'
import { ApiError } from '@finobo/api-contracts/client'
import { UpdatePasswordResponse } from '@finobo/api-contracts/generated/zod'

import { mapApiError, type MutationResult } from '~/lib/api/action-result'
import { clearSessionCookies, setSessionCookies } from '~/lib/auth/session'

import { AUTH_ERROR, type AuthErrorCode } from './lib/auth-error-codes'

/** What `updatePassword` answers with: the account on success, an auth error key otherwise. */
export type PasswordChangeResult = MutationResult<AuthErrorCode> & {
  user?: { id: string; email: string | null }
}

/** The password change, outside the server fn because Vitest cannot invoke a `createServerFn`. */
export async function changePassword(data: {
  password: string
  confirm: string
}): Promise<PasswordChangeResult> {
  try {
    // The change revoked this session, so the cookies must be replaced or the next request 401s.
    const { user, session } = UpdatePasswordResponse.parse(await updateAccountPassword(data))
    setSessionCookies(session)
    return { error: null, user }
  } catch (error) {
    // Sessions are revoked either way; only `details` says which password still works.
    if (error instanceof ApiError && error.status === 401) {
      clearSessionCookies()
      return { error: passwordFailure(error.details) }
    }
    if (!(error instanceof ApiError)) throw error

    return {
      error: mapApiError(error, AUTH_ERROR.UPDATE_PASSWORD_FAILED, {
        too_many_requests: AUTH_ERROR.RATE_LIMITED,
        bad_gateway: AUTH_ERROR.SERVICE_UNAVAILABLE,
      }),
    }
  }
}

/** Which of the two 401s this is; unreadable details claim only that the session is gone. */
export function passwordFailure(details: unknown): AuthErrorCode {
  const outcome = updatePasswordFailureDetailsSchema.safeParse(details)
  if (!outcome.success) return AUTH_ERROR.SESSION_EXPIRED

  return outcome.data.passwordChanged
    ? AUTH_ERROR.PASSWORD_UPDATED_SIGN_IN_AGAIN
    : AUTH_ERROR.PASSWORD_UNCHANGED_SIGN_IN_AGAIN
}
