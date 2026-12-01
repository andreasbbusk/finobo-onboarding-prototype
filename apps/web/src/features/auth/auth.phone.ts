import { ApiError } from '@finobo/api-contracts/client'
import {
  confirmPhoneChange as confirmAccountPhoneChange,
  updatePhone as updateAccountPhone,
  type ConfirmPhoneChangeRequest,
  type UpdatePhoneRequest,
} from '@finobo/api-contracts/generated/client'
import { UpdatePhoneResponse } from '@finobo/api-contracts/generated/zod'

import { mapApiError, type MutationResult } from '~/lib/api/action-result'

import { AUTH_ERROR, type AuthErrorCode } from './lib/auth-error-codes'

/** What the start step answers with: the flow id the confirm step sends back, or an auth error key. */
export type PhoneChangeResult = MutationResult<AuthErrorCode> & { flowId?: string }

const PHONE_API_ERRORS = {
  too_many_requests: AUTH_ERROR.RATE_LIMITED,
  bad_gateway: AUTH_ERROR.SERVICE_UNAVAILABLE,
  unauthorized: AUTH_ERROR.SESSION_EXPIRED,
} as const

/** Texts a code to the new number, outside the server fn because Vitest cannot invoke a `createServerFn`. */
export async function startPhoneChange(data: UpdatePhoneRequest): Promise<PhoneChangeResult> {
  try {
    const { flowId } = UpdatePhoneResponse.parse(await updateAccountPhone(data))
    return { error: null, flowId }
  } catch (error) {
    if (!(error instanceof ApiError)) throw error
    return {
      error: mapApiError(error, AUTH_ERROR.UPDATE_PHONE_FAILED, {
        ...PHONE_API_ERRORS,
        bad_request: AUTH_ERROR.PHONE_UNCHANGED,
      }),
    }
  }
}

export async function confirmPhoneChange(
  data: ConfirmPhoneChangeRequest,
): Promise<MutationResult<AuthErrorCode>> {
  try {
    await confirmAccountPhoneChange(data)
    return { error: null }
  } catch (error) {
    if (!(error instanceof ApiError)) throw error
    // One 400 covers a wrong code and an unknown, expired or spent flow.
    return {
      error: mapApiError(error, AUTH_ERROR.UPDATE_PHONE_FAILED, {
        ...PHONE_API_ERRORS,
        bad_request: AUTH_ERROR.INVALID_PHONE_CHANGE_CODE,
      }),
    }
  }
}
