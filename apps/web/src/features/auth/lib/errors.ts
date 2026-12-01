import * as m from '~/paraglide/messages.js'

import { AUTH_ERROR, type AuthErrorCode } from './auth-error-codes'

export { AUTH_ERROR, type AuthErrorCode }

const TRANSLATORS: Record<AuthErrorCode, () => string> = {
  [AUTH_ERROR.GENERIC]: m.auth_error_generic,
  [AUTH_ERROR.INVALID_CREDENTIALS]: m.auth_error_invalid_credentials,
  [AUTH_ERROR.SIGNUP_FAILED]: m.auth_error_signup_failed,
  [AUTH_ERROR.ACCOUNT_EXISTS]: m.auth_error_account_exists,
  [AUTH_ERROR.INVALID_SIGNUP_CODE]: m.auth_error_invalid_signup_code,
  [AUTH_ERROR.SIGNUP_EXPIRED]: m.auth_error_signup_expired,
  [AUTH_ERROR.FORGOT_PASSWORD_FAILED]: m.auth_error_forgot_password_failed,
  [AUTH_ERROR.INVALID_RESET_CODE]: m.auth_error_invalid_reset_code,
  [AUTH_ERROR.RESET_EXPIRED]: m.auth_error_reset_expired,
  [AUTH_ERROR.RESET_PASSWORD_REFUSED]: m.auth_error_reset_password_refused,
  [AUTH_ERROR.EMAIL_IN_USE]: m.auth_error_email_in_use,
  [AUTH_ERROR.EMAIL_UNCHANGED]: m.auth_error_email_unchanged,
  [AUTH_ERROR.INVALID_EMAIL_CHANGE_CODE]: m.auth_error_invalid_email_change_code,
  [AUTH_ERROR.EMAIL_CHANGE_EXPIRED]: m.auth_error_email_change_expired,
  [AUTH_ERROR.UPDATE_EMAIL_FAILED]: m.auth_error_update_email_failed,
  [AUTH_ERROR.PHONE_UNCHANGED]: m.auth_error_phone_unchanged,
  [AUTH_ERROR.INVALID_PHONE_CHANGE_CODE]: m.auth_error_invalid_phone_change_code,
  [AUTH_ERROR.UPDATE_PHONE_FAILED]: m.auth_error_update_phone_failed,
  [AUTH_ERROR.UPDATE_PASSWORD_FAILED]: m.auth_error_update_password_failed,
  [AUTH_ERROR.PASSWORD_UPDATED_SIGN_IN_AGAIN]: m.auth_error_password_updated_sign_in_again,
  [AUTH_ERROR.PASSWORD_UNCHANGED_SIGN_IN_AGAIN]: m.auth_error_password_unchanged_sign_in_again,
  [AUTH_ERROR.VERIFY_EMAIL_FAILED]: m.auth_error_verify_email_failed,
  [AUTH_ERROR.SESSION_EXPIRED]: m.auth_error_session_expired,
  [AUTH_ERROR.RATE_LIMITED]: m.auth_error_rate_limited,
  [AUTH_ERROR.SERVICE_UNAVAILABLE]: m.auth_error_service_unavailable,
}

/** Resolve an auth error code to localized copy for display. */
export function translateAuthError(code: AuthErrorCode): string {
  const translate = TRANSLATORS[code]
  return translate?.() ?? TRANSLATORS[AUTH_ERROR.GENERIC]()
}
