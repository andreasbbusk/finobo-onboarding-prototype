import { deleteCookie, setCookie } from '@tanstack/react-start/server'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import {
  ACCESS_TOKEN_COOKIE,
  EMAIL_CHANGE_COOKIE,
  PASSWORD_RESET_COOKIE,
  REFRESH_TOKEN_COOKIE,
  SIGNUP_COOKIE,
} from '../cookie-names'
import {
  clearSessionCookies,
  setEmailChangeFlowId,
  setPasswordResetFlowId,
  setSessionCookies,
  setSignupFlowId,
} from '../session'

const setCookieMock = vi.mocked(setCookie)
const deleteCookieMock = vi.mocked(deleteCookie)

const flowId = '7a1c4f88-2d3e-4a95-9c07-8b5f6e2d1a43'

const session = {
  accessToken: 'issued-access-token',
  refreshToken: 'issued-refresh-token',
  expiresAt: 1_800_000_000,
}

/** Every writer in this module, and the cookie each one writes. */
const writers: ReadonlyArray<readonly [string, () => void]> = [
  [ACCESS_TOKEN_COOKIE, () => setSessionCookies(session)],
  [REFRESH_TOKEN_COOKIE, () => setSessionCookies(session)],
  [EMAIL_CHANGE_COOKIE, () => setEmailChangeFlowId(flowId)],
  [SIGNUP_COOKIE, () => setSignupFlowId(flowId)],
  [PASSWORD_RESET_COOKIE, () => setPasswordResetFlowId(flowId)],
]

beforeEach(() => {
  setCookieMock.mockReset()
  deleteCookieMock.mockReset()
})

describe('the auth cookie options', () => {
  // A token or flow id JavaScript can read is one an injected script can read.
  it.each(writers)('writes %s with httpOnly', (name, write) => {
    write()

    const options = optionsFor(name)

    expect(options).toBeDefined()
    expect(options?.httpOnly).toBe(true)
  })

  it('records every cookie the two flow writers set', () => {
    setSessionCookies(session)

    expect(setCookieMock.mock.calls.map(([name]) => name)).toEqual([
      ACCESS_TOKEN_COOKIE,
      REFRESH_TOKEN_COOKIE,
    ])
  })

  it('writes the flow-id cookies with a path and a lifetime of their own', () => {
    setSignupFlowId(flowId)

    const options = optionsFor(SIGNUP_COOKIE)

    expect(options?.path).toBe('/')
    expect(options?.maxAge).toBeGreaterThan(0)
  })
})

describe('clearSessionCookies', () => {
  // A token cookie left behind keeps this device signed in after it signs out.
  it('deletes the access and refresh token cookies on the path they were written with', () => {
    clearSessionCookies()

    expect(deleteCookieMock.mock.calls).toEqual([
      [ACCESS_TOKEN_COOKIE, { path: '/' }],
      [REFRESH_TOKEN_COOKIE, { path: '/' }],
    ])
  })
})

/** The options the module passed for one cookie, or undefined if it never wrote it. */
function optionsFor(name: string) {
  const call = setCookieMock.mock.calls.find(([written]) => written === name)

  return call?.[2] as { httpOnly?: boolean; path?: string; maxAge?: number } | undefined
}
