import {
  confirmSignUp as confirmAccountRegistration,
  signup as openRegistration,
  verifyEmail as resendRegistrationCode,
} from '@finobo/api-contracts/generated/client'
import {
  ConfirmSignUpResponse,
  SignUpResponse,
  type SignUpRequest,
} from '@finobo/api-contracts/generated/zod'
import { ApiError } from '@finobo/api-contracts/client'

import { mapApiError, type MutationResult } from '~/lib/api/action-result'
import {
  clearSignupFlowId,
  getSignupFlowId,
  setSignupFlowId,
  setSessionCookies,
} from '~/lib/auth/session'

import { AUTH_ERROR, type AuthErrorCode } from './lib/auth-error-codes'

/** What a registration step answers with: the account on the one that finishes it, a key otherwise. */
export type RegistrationResult = MutationResult<AuthErrorCode> & {
  user?: { id: string; email: string | null }
}

/** The registration steps, outside the server fns because Vitest cannot invoke a `createServerFn`. */
export async function startRegistration(
  data: SignUpRequest,
): Promise<MutationResult<AuthErrorCode>> {
  try {
    // httpOnly cookie, not the response: JavaScript has no use for the flow id.
    const { flowId } = SignUpResponse.parse(await openRegistration(data))
    setSignupFlowId(flowId)
    return { error: null }
  } catch (error) {
    return refusal(error, AUTH_ERROR.SIGNUP_FAILED, { conflict: AUTH_ERROR.ACCOUNT_EXISTS })
  }
}

export async function confirmRegistration(data: { code: string }): Promise<RegistrationResult> {
  const flowId = getSignupFlowId()
  if (!flowId) {
    return { error: AUTH_ERROR.SIGNUP_EXPIRED }
  }

  try {
    const { user, session } = ConfirmSignUpResponse.parse(
      await confirmAccountRegistration({ ...data, flowId }),
    )
    setSessionCookies(session)
    clearSignupFlowId()
    return { error: null, user }
  } catch (error) {
    return refusal(error, AUTH_ERROR.SIGNUP_FAILED, {
      bad_request: AUTH_ERROR.INVALID_SIGNUP_CODE,
    })
  }
}

export async function resendRegistration(): Promise<MutationResult<AuthErrorCode>> {
  const flowId = getSignupFlowId()
  if (!flowId) {
    return { error: AUTH_ERROR.SIGNUP_EXPIRED }
  }

  try {
    await resendRegistrationCode({ flowId })
    return { error: null }
  } catch (error) {
    // Unknown, expired or spent alike: nothing is left to confirm, so the customer starts over.
    const result = refusal(error, AUTH_ERROR.VERIFY_EMAIL_FAILED, {
      bad_request: AUTH_ERROR.SIGNUP_EXPIRED,
    })

    // The API will not act on this flow again, so a kept id would only lead to refusals.
    if (result.error === AUTH_ERROR.SIGNUP_EXPIRED) clearSignupFlowId()

    return result
  }
}

function refusal(
  error: unknown,
  fallback: AuthErrorCode,
  overrides: Partial<Record<'bad_request' | 'conflict', AuthErrorCode>>,
): RegistrationResult {
  if (!(error instanceof ApiError)) throw error

  return {
    error: mapApiError(error, fallback, {
      too_many_requests: AUTH_ERROR.RATE_LIMITED,
      bad_gateway: AUTH_ERROR.SERVICE_UNAVAILABLE,
      ...overrides,
    }),
  }
}
