/** Canonical PostHog event names — snake_case with domain prefix. */
export const AnalyticsEvent = {
  AUTH_LOGGED_OUT: 'auth_logged_out',
  AUTH_PASSWORD_RESET_REQUESTED: 'auth_password_reset_requested',
  CALCULATOR_STEP_COMPLETED: 'calculator_step_completed',
  CALCULATOR_ECONOMIC_CHECK_VIEWED: 'calculator_economic_check_viewed',
  CALCULATOR_ECONOMIC_CHECK_ABANDONED: 'calculator_economic_check_abandoned',
  CALCULATOR_OTP_FAILED: 'calculator_otp_failed',
  CALCULATOR_OTP_RESENT: 'calculator_otp_resent',
  CALCULATOR_OTP_RENEW_FAILED: 'calculator_otp_renew_failed',
  CALCULATOR_OTP_RENEW_RESENT: 'calculator_otp_renew_resent',
  CALENDAR_VIEWED: 'calendar_viewed',
} as const

export type AnalyticsEventName = (typeof AnalyticsEvent)[keyof typeof AnalyticsEvent]
