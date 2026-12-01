import {
  confirmCurrentEmail as proveCurrentEmail,
  confirmEmailChange as proveNewEmail,
  updateEmail as openEmailChange,
} from '@finobo/api-contracts/generated/client'
import { UpdateEmailResponse, type UpdateEmailRequest } from '@finobo/api-contracts/generated/zod'
import { ApiError } from '@finobo/api-contracts/client'

import { mapApiError, type MutationResult } from '~/lib/api/action-result'
import {
  clearEmailChangeFlowId,
  getEmailChangeFlowId,
  setEmailChangeFlowId,
} from '~/lib/auth/session'

import { AUTH_ERROR, type AuthErrorCode } from './lib/auth-error-codes'

/** The email change steps, outside the server fns because Vitest cannot invoke a `createServerFn`. */
export async function startEmailChange(
  data: UpdateEmailRequest,
): Promise<MutationResult<AuthErrorCode>> {
  try {
    // httpOnly cookie: only the confirm steps need the flow id.
    const { flowId } = UpdateEmailResponse.parse(await openEmailChange(data))
    setEmailChangeFlowId(flowId)
    return { error: null }
  } catch (error) {
    if (!(error instanceof ApiError)) throw error

    return {
      error: mapApiError(error, AUTH_ERROR.UPDATE_EMAIL_FAILED, {
        ...TRANSPORT_ERRORS,
        bad_request: AUTH_ERROR.EMAIL_UNCHANGED,
        unauthorized: AUTH_ERROR.SESSION_EXPIRED,
      }),
    }
  }
}

export async function confirmCurrentEmail(data: {
  code: string
}): Promise<MutationResult<AuthErrorCode>> {
  const flowId = getEmailChangeFlowId()
  if (!flowId) {
    return { error: AUTH_ERROR.EMAIL_CHANGE_EXPIRED }
  }

  try {
    await proveCurrentEmail({ ...data, flowId })
    // The cookie lives 20 minutes and each code 15, so a slow first step must not leave the second without it.
    setEmailChangeFlowId(flowId)
    return { error: null }
  } catch (error) {
    if (!(error instanceof ApiError)) throw error

    return {
      error: mapApiError(error, AUTH_ERROR.UPDATE_EMAIL_FAILED, {
        ...TRANSPORT_ERRORS,
        // The API moved the flow on before the second mail was refused, so this code cannot be retried.
        bad_gateway: AUTH_ERROR.EMAIL_CHANGE_EXPIRED,
        bad_request: AUTH_ERROR.INVALID_EMAIL_CHANGE_CODE,
        unauthorized: AUTH_ERROR.SESSION_EXPIRED,
      }),
    }
  }
}

export async function confirmNewEmail(data: {
  code: string
}): Promise<MutationResult<AuthErrorCode>> {
  const flowId = getEmailChangeFlowId()
  if (!flowId) {
    return { error: AUTH_ERROR.EMAIL_CHANGE_EXPIRED }
  }

  try {
    await proveNewEmail({ ...data, flowId })
    clearEmailChangeFlowId()
    return { error: null }
  } catch (error) {
    if (!(error instanceof ApiError)) throw error

    return {
      error: mapApiError(error, AUTH_ERROR.UPDATE_EMAIL_FAILED, {
        ...TRANSPORT_ERRORS,
        bad_request: AUTH_ERROR.INVALID_EMAIL_CHANGE_CODE,
        conflict: AUTH_ERROR.EMAIL_IN_USE,
        unauthorized: AUTH_ERROR.SESSION_EXPIRED,
      }),
    }
  }
}

const TRANSPORT_ERRORS = {
  too_many_requests: AUTH_ERROR.RATE_LIMITED,
  bad_gateway: AUTH_ERROR.SERVICE_UNAVAILABLE,
} as const
