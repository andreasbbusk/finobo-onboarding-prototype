import * as m from '~/paraglide/messages.js'

/** Stable i18n keys for household invite accept — never user-facing copy in actions or state. */
export const HOUSEHOLD_INVITE_ERROR = {
  GENERIC: 'household_invite_error_generic',
  SESSION_EXPIRED: 'household_invite_error_session_expired',
} as const

export type HouseholdInviteErrorCode =
  (typeof HOUSEHOLD_INVITE_ERROR)[keyof typeof HOUSEHOLD_INVITE_ERROR]

const TRANSLATORS: Record<HouseholdInviteErrorCode, () => string> = {
  [HOUSEHOLD_INVITE_ERROR.GENERIC]: m.household_invite_error_generic,
  [HOUSEHOLD_INVITE_ERROR.SESSION_EXPIRED]: m.household_invite_error_session_expired,
}

/** Resolve a household invite error code to localized copy for display. */
export function translateHouseholdInviteError(code: HouseholdInviteErrorCode): string {
  const translate = TRANSLATORS[code]
  return translate?.() ?? TRANSLATORS[HOUSEHOLD_INVITE_ERROR.GENERIC]()
}
