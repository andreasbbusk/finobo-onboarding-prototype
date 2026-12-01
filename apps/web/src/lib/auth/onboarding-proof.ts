import { createHmac, timingSafeEqual } from 'node:crypto'

import {
  ONBOARDING_OTP_CHALLENGE_COOKIE,
  ONBOARDING_PHONE_VERIFIED_COOKIE,
  phoneVerifiedPayloadSchema,
} from '@finobo/api-contracts/shared'
import { deleteCookie, getCookie, setCookie } from '@tanstack/react-start/server'

import { resolveOnboardingProofSecret, servesHttps } from '~/lib/env'

const SEPARATOR = '.'

const baseCookieOptions = {
  httpOnly: true,
  secure: servesHttps(),
  sameSite: 'lax' as const,
  path: '/',
}

function verifySignedPayload(token: string, secret: string): string | null {
  const separatorIndex = token.lastIndexOf(SEPARATOR)
  if (separatorIndex <= 0) return null

  const payload = token.slice(0, separatorIndex)
  const signature = token.slice(separatorIndex + 1)
  const expected = createHmac('sha256', secret).update(payload).digest('base64url')

  const left = Buffer.from(signature)
  const right = Buffer.from(expected)
  if (left.length !== right.length || !timingSafeEqual(left, right)) {
    return null
  }

  return payload
}

function decodePhoneVerifiedToken(token: string, secret: string) {
  const payload = verifySignedPayload(token, secret)
  if (!payload) return null
  try {
    const parsed: unknown = JSON.parse(payload)
    const result = phoneVerifiedPayloadSchema.safeParse(parsed)
    if (!result.success) return null
    if (result.data.exp <= Math.floor(Date.now() / 1000)) return null
    return result.data
  } catch {
    return null
  }
}

export function setOtpChallengeCookie(token: string, maxAgeSeconds: number): void {
  setCookie(ONBOARDING_OTP_CHALLENGE_COOKIE, token, {
    ...baseCookieOptions,
    maxAge: maxAgeSeconds,
  })
}

export function setPhoneVerifiedCookie(token: string, maxAgeSeconds: number): void {
  deleteCookie(ONBOARDING_OTP_CHALLENGE_COOKIE, { path: '/' })
  setCookie(ONBOARDING_PHONE_VERIFIED_COOKIE, token, {
    ...baseCookieOptions,
    maxAge: maxAgeSeconds,
  })
}

export function getOnboardingProofCookieHeader(): string | undefined {
  const parts = [ONBOARDING_OTP_CHALLENGE_COOKIE, ONBOARDING_PHONE_VERIFIED_COOKIE]
    .map((name) => {
      const value = getCookie(name)
      return value ? { name, value } : null
    })
    .filter((entry): entry is { name: string; value: string } => Boolean(entry))
    .map((entry) => `${entry.name}=${encodeURIComponent(entry.value)}`)

  return parts.length > 0 ? parts.join('; ') : undefined
}

export function clearOnboardingProofCookies(): void {
  deleteCookie(ONBOARDING_OTP_CHALLENGE_COOKIE, { path: '/' })
  deleteCookie(ONBOARDING_PHONE_VERIFIED_COOKIE, { path: '/' })
}

export function hasPhoneVerifiedCookie(): boolean {
  const secret = resolveOnboardingProofSecret()
  if (!secret) return false

  const token = getCookie(ONBOARDING_PHONE_VERIFIED_COOKIE)
  if (!token) return false

  return decodePhoneVerifiedToken(token, secret) !== null
}
