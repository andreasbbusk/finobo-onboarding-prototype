import { z } from 'zod'

/** httpOnly cookie names for the pre-account onboarding proof chain (web domain). */
export const ONBOARDING_OTP_CHALLENGE_COOKIE = 'finobo_otp_challenge'
export const ONBOARDING_PHONE_VERIFIED_COOKIE = 'finobo_phone_verified'

export const ONBOARDING_PROOF_PURPOSE = {
  OTP_CHALLENGE: 'otp_challenge',
  PHONE_VERIFIED: 'phone_verified',
} as const

export const otpChallengePayloadSchema = z.object({
  purpose: z.literal(ONBOARDING_PROOF_PURPOSE.OTP_CHALLENGE),
  phone: z.string(),
  codeHash: z.string(),
  exp: z.number(),
})

export const phoneVerifiedPayloadSchema = z.object({
  purpose: z.literal(ONBOARDING_PROOF_PURPOSE.PHONE_VERIFIED),
  phone: z.string(),
  exp: z.number(),
})

export type OtpChallengePayload = z.infer<typeof otpChallengePayloadSchema>
export type PhoneVerifiedPayload = z.infer<typeof phoneVerifiedPayloadSchema>
