import {
  confirmPasswordReset as confirmAccountPasswordReset,
  forgotPassword as openPasswordReset,
} from '@finobo/api-contracts/generated/client'
import {
  ConfirmPasswordResetResponse,
  ForgotPasswordResponse,
  type ForgotPasswordRequest,
} from '@finobo/api-contracts/generated/zod'
import { ApiError } from '@finobo/api-contracts/client'

import { mapApiError, type MutationResult } from '~/lib/api/action-result'
import {
  clearPasswordResetFlowId,
  getPasswordResetFlowId,
  setPasswordResetFlowId,
  setSessionCookies,
} from '~/lib/auth/session'

import { passwordFailure } from './auth.password'
import { AUTH_ERROR, type AuthErrorCode } from './lib/auth-error-codes'

/** What a reset step answers with: the account on the one that finishes it, a key otherwise. */
export type PasswordResetResult = MutationResult<AuthErrorCode> & {
  user?: { id: string; email: string | null }
}

/** The reset steps, outside the server fns because Vitest cannot invoke a `createServerFn`. */
export async function startPasswordReset(
  data: ForgotPasswordRequest,
): Promise<MutationResult<AuthErrorCode>> {
  try {
    // httpOnly cookie, not the response: JavaScript has no use for the flow id.
    const { flowId } = ForgotPasswordResponse.parse(await openPasswordReset(data))
    setPasswordResetFlowId(flowId)
    return { error: null }
  } catch (error) {
    if (!(error instanceof ApiError)) throw error

    return { error: mapApiError(error, AUTH_ERROR.FORGOT_PASSWORD_FAILED, TRANSPORT_ERRORS) }
  }
}

export async function confirmPasswordReset(data: {
  code: string
  password: string
  confirm: string
}): Promise<PasswordResetResult> {
  const flowId = getPasswordResetFlowId()
  if (!flowId) {
    return { error: AUTH_ERROR.RESET_EXPIRED }
  }

  try {
    const { user, session } = ConfirmPasswordResetResponse.parse(
      await confirmAccountPasswordReset({ ...data, flowId }),
    )
    setSessionCookies(session)
    clearPasswordResetFlowId()
    return { error: null, user }
  } catch (error) {
    if (!(error instanceof ApiError)) throw error

    // Not a stale session (none was presented): the reset revoked every session, then the
    // password or the sign-in failed, which mean opposite things about the password.
    if (error.status === 401) {
      clearPasswordResetFlowId()
      return { error: refusedPassword(passwordFailure(error.details)) }
    }

    return {
      error: mapApiError(error, AUTH_ERROR.UPDATE_PASSWORD_FAILED, {
        ...TRANSPORT_ERRORS,
        // Kept, so the customer can try the code again.
        bad_request: AUTH_ERROR.INVALID_RESET_CODE,
      }),
    }
  }
}

/** A refused password starts a new reset: a resetting customer has no current password. */
function refusedPassword(failure: AuthErrorCode): AuthErrorCode {
  return failure === AUTH_ERROR.PASSWORD_UNCHANGED_SIGN_IN_AGAIN
    ? AUTH_ERROR.RESET_PASSWORD_REFUSED
    : failure
}

const TRANSPORT_ERRORS = {
  too_many_requests: AUTH_ERROR.RATE_LIMITED,
  bad_gateway: AUTH_ERROR.SERVICE_UNAVAILABLE,
} as const
