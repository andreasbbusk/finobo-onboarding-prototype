import { AUTH_ERROR, type AuthErrorCode } from './auth-error-codes'

/** Whether a reset refusal means the flow is gone, so the form returns to the address step. */
export function leavesTheCodeStep(
  error: AuthErrorCode | null | undefined,
): error is typeof AUTH_ERROR.RESET_EXPIRED | typeof AUTH_ERROR.RESET_PASSWORD_REFUSED {
  return error === AUTH_ERROR.RESET_EXPIRED || error === AUTH_ERROR.RESET_PASSWORD_REFUSED
}
