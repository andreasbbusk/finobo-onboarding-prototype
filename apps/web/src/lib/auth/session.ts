import type { AuthSession } from '@finobo/api-contracts/generated/client'
import { deleteCookie, getCookie, setCookie } from '@tanstack/react-start/server'

import { servesHttps } from '~/lib/env'

import { getAccessTokenOverride, hasAccessTokenOverride } from './access-token-override'
import {
  ACCESS_TOKEN_COOKIE,
  EMAIL_CHANGE_COOKIE,
  EMAIL_CHANGE_COOKIE_MAX_AGE_SECONDS,
  PASSWORD_RESET_COOKIE,
  PASSWORD_RESET_COOKIE_MAX_AGE_SECONDS,
  REFRESH_TOKEN_COOKIE,
  REFRESH_TOKEN_COOKIE_MAX_AGE_SECONDS,
  SIGNUP_COOKIE,
  SIGNUP_COOKIE_MAX_AGE_SECONDS,
} from './cookie-names'

const baseCookieOptions = {
  httpOnly: true,
  secure: servesHttps(),
  sameSite: 'lax' as const,
  path: '/',
}

export function getAccessToken(): string | undefined {
  if (hasAccessTokenOverride()) {
    return getAccessTokenOverride()
  }
  return getCookie(ACCESS_TOKEN_COOKIE)
}

export function getRefreshToken(): string | undefined {
  return getCookie(REFRESH_TOKEN_COOKIE)
}

export function setSessionCookies(session: AuthSession): void {
  setCookie(ACCESS_TOKEN_COOKIE, session.accessToken, baseCookieOptions)
  setCookie(REFRESH_TOKEN_COOKIE, session.refreshToken, {
    ...baseCookieOptions,
    maxAge: REFRESH_TOKEN_COOKIE_MAX_AGE_SECONDS,
  })
}

export function clearSessionCookies(): void {
  deleteCookie(ACCESS_TOKEN_COOKIE, { path: '/' })
  deleteCookie(REFRESH_TOKEN_COOKIE, { path: '/' })
}

export function getEmailChangeFlowId(): string | undefined {
  return getCookie(EMAIL_CHANGE_COOKIE)
}

export function setEmailChangeFlowId(flowId: string): void {
  setCookie(EMAIL_CHANGE_COOKIE, flowId, {
    ...baseCookieOptions,
    maxAge: EMAIL_CHANGE_COOKIE_MAX_AGE_SECONDS,
  })
}

export function clearEmailChangeFlowId(): void {
  deleteCookie(EMAIL_CHANGE_COOKIE, { path: '/' })
}

export function getSignupFlowId(): string | undefined {
  return getCookie(SIGNUP_COOKIE)
}

export function setSignupFlowId(flowId: string): void {
  setCookie(SIGNUP_COOKIE, flowId, {
    ...baseCookieOptions,
    maxAge: SIGNUP_COOKIE_MAX_AGE_SECONDS,
  })
}

export function clearSignupFlowId(): void {
  deleteCookie(SIGNUP_COOKIE, { path: '/' })
}

export function getPasswordResetFlowId(): string | undefined {
  return getCookie(PASSWORD_RESET_COOKIE)
}

export function setPasswordResetFlowId(flowId: string): void {
  setCookie(PASSWORD_RESET_COOKIE, flowId, {
    ...baseCookieOptions,
    maxAge: PASSWORD_RESET_COOKIE_MAX_AGE_SECONDS,
  })
}

export function clearPasswordResetFlowId(): void {
  deleteCookie(PASSWORD_RESET_COOKIE, { path: '/' })
}
