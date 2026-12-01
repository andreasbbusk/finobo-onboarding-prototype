import { AUTH_ERROR, type AuthErrorCode } from './auth-error-codes'

/** Whether a registration refusal means the flow is gone, so the form returns to its first step. */
export function leavesTheCodeStep(
  error: AuthErrorCode | null | undefined,
): error is typeof AUTH_ERROR.SIGNUP_EXPIRED {
  return error === AUTH_ERROR.SIGNUP_EXPIRED
}
