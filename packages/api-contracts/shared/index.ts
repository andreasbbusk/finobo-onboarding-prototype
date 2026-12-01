export {
  API_ERROR_CODES,
  apiErrorCodeSchema,
  apiErrorSchema,
  updatePasswordFailureDetailsSchema,
  type ApiError,
  type ApiErrorCode,
} from './errors'
export {
  CLIENT_IP_HEADER,
  POSTHOG_DISTINCT_ID_HEADER,
  POSTHOG_SESSION_ID_HEADER,
  PROXY_SECRET_HEADER,
} from './headers'
export {
  ONBOARDING_OTP_CHALLENGE_COOKIE,
  ONBOARDING_PHONE_VERIFIED_COOKIE,
  ONBOARDING_PROOF_PURPOSE,
  otpChallengePayloadSchema,
  phoneVerifiedPayloadSchema,
  type OtpChallengePayload,
  type PhoneVerifiedPayload,
} from './onboarding-cookies'
export {
  PASSWORD_CHARACTER_CLASSES,
  PASSWORD_MAX_LENGTH,
  PASSWORD_MIN_LENGTH,
  PASSWORD_POLICY_MESSAGE,
  PASSWORD_SYMBOLS,
  meetsPasswordPolicy,
} from './password'
export { DANISH_PHONE_E164_REGEX, danishPhoneSchema, normalizeDanishPhone } from './phone'
