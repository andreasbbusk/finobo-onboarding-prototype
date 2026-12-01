import * as m from '~/paraglide/messages.js'

/** Stable i18n keys for profile — never user-facing copy in actions or state. */
export const PROFILE_ERROR = {
  GENERIC: 'profile_save_error',
  COMPLETE_SIGNUP: 'profile_error_complete_signup',
  SESSION_EXPIRED: 'profile_error_session_expired',
} as const

export type ProfileErrorCode = (typeof PROFILE_ERROR)[keyof typeof PROFILE_ERROR]

const TRANSLATORS: Record<ProfileErrorCode, () => string> = {
  [PROFILE_ERROR.GENERIC]: m.profile_save_error,
  [PROFILE_ERROR.COMPLETE_SIGNUP]: m.profile_error_complete_signup,
  [PROFILE_ERROR.SESSION_EXPIRED]: m.profile_error_session_expired,
}

/** Resolve a profile error code to localized copy for display. */
export function translateProfileError(code: ProfileErrorCode): string {
  const translate = TRANSLATORS[code]
  return translate?.() ?? TRANSLATORS[PROFILE_ERROR.GENERIC]()
}
