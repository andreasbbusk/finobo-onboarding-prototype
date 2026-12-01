import * as m from '~/paraglide/messages.js'

export const ONBOARDING_ERROR = {
  GENERIC: 'onboarding_error_generic',
  SEARCH_ADDRESS: 'onboarding_error_search_address',
  ENRICH_ADDRESS: 'onboarding_error_enrich_address',
  LIST_BANKS: 'onboarding_error_list_banks',
  ESTIMATE_FIXED_EXPENSES: 'onboarding_error_estimate_fixed_expenses',
  RATE_LIMITED: 'onboarding_error_rate_limited',
  SERVICE_UNAVAILABLE: 'onboarding_error_service_unavailable',
  SEND_OTP: 'onboarding_error_send_otp',
  VERIFY_OTP: 'onboarding_error_verify_otp',
  INVALID_VERIFICATION_CODE: 'onboarding_error_invalid_verification_code',
  CALCULATE_SAVINGS: 'onboarding_error_calculate_savings',
  ACCEPT_ECONOMIC_CHECK: 'onboarding_error_accept_economic_check',
  MEETING_SLOTS: 'onboarding_error_meeting_slots',
  BOOK_MEETING: 'onboarding_error_book_meeting',
  SLOT_TAKEN: 'onboarding_error_slot_taken',
  BOOKING_IN_PROGRESS: 'onboarding_error_booking_in_progress',
  BOOKING_NOT_CONFIRMED: 'onboarding_error_booking_not_confirmed',
  PHONE_PROOF_REQUIRED: 'onboarding_error_phone_proof_required',
} as const

export type OnboardingErrorCode = (typeof ONBOARDING_ERROR)[keyof typeof ONBOARDING_ERROR]

const TRANSLATORS: Record<OnboardingErrorCode, () => string> = {
  [ONBOARDING_ERROR.GENERIC]: m.onboarding_error_generic,
  [ONBOARDING_ERROR.SEARCH_ADDRESS]: m.onboarding_error_search_address,
  [ONBOARDING_ERROR.ENRICH_ADDRESS]: m.onboarding_error_enrich_address,
  [ONBOARDING_ERROR.LIST_BANKS]: m.onboarding_error_list_banks,
  [ONBOARDING_ERROR.ESTIMATE_FIXED_EXPENSES]: m.onboarding_error_estimate_fixed_expenses,
  [ONBOARDING_ERROR.RATE_LIMITED]: m.onboarding_error_rate_limited,
  [ONBOARDING_ERROR.SERVICE_UNAVAILABLE]: m.onboarding_error_service_unavailable,
  [ONBOARDING_ERROR.SEND_OTP]: m.onboarding_error_send_otp,
  [ONBOARDING_ERROR.VERIFY_OTP]: m.onboarding_error_verify_otp,
  [ONBOARDING_ERROR.INVALID_VERIFICATION_CODE]: m.onboarding_error_invalid_verification_code,
  [ONBOARDING_ERROR.CALCULATE_SAVINGS]: m.onboarding_error_calculate_savings,
  [ONBOARDING_ERROR.ACCEPT_ECONOMIC_CHECK]: m.onboarding_error_accept_economic_check,
  [ONBOARDING_ERROR.MEETING_SLOTS]: m.onboarding_error_meeting_slots,
  [ONBOARDING_ERROR.BOOK_MEETING]: m.onboarding_error_book_meeting,
  [ONBOARDING_ERROR.SLOT_TAKEN]: m.onboarding_error_slot_taken,
  [ONBOARDING_ERROR.BOOKING_IN_PROGRESS]: m.onboarding_error_booking_in_progress,
  [ONBOARDING_ERROR.BOOKING_NOT_CONFIRMED]: m.onboarding_error_booking_not_confirmed,
  [ONBOARDING_ERROR.PHONE_PROOF_REQUIRED]: m.onboarding_error_phone_proof_required,
}

export class OnboardingRequestError extends Error {
  constructor(readonly code: OnboardingErrorCode) {
    super(code)
    this.name = 'OnboardingRequestError'
  }
}

export function onboardingErrorMessage(error: unknown): string {
  const code = error instanceof OnboardingRequestError ? error.code : ONBOARDING_ERROR.GENERIC
  return TRANSLATORS[code]()
}
