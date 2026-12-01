import { describe, expect, it } from 'vitest'

import { AUTH_ERROR } from '../lib/auth-error-codes'
import { leavesTheCodeStep } from '../lib/reset-step'

describe('leavesTheCodeStep', () => {
  it.each([AUTH_ERROR.RESET_EXPIRED, AUTH_ERROR.RESET_PASSWORD_REFUSED])(
    'ends the code step once the flow is gone (%s)',
    (error) => {
      expect(leavesTheCodeStep(error)).toBe(true)
    },
  )

  // The password-updated 401 keeps the step: that customer is sent on to sign in.
  it.each([
    AUTH_ERROR.INVALID_RESET_CODE,
    AUTH_ERROR.PASSWORD_UPDATED_SIGN_IN_AGAIN,
    AUTH_ERROR.SESSION_EXPIRED,
    AUTH_ERROR.RATE_LIMITED,
    AUTH_ERROR.SERVICE_UNAVAILABLE,
    AUTH_ERROR.UPDATE_PASSWORD_FAILED,
  ])('keeps the code step for %s', (error) => {
    expect(leavesTheCodeStep(error)).toBe(false)
  })

  it('does not read the password change s refusal as its own', () => {
    expect(leavesTheCodeStep(AUTH_ERROR.PASSWORD_UNCHANGED_SIGN_IN_AGAIN)).toBe(false)
  })

  it('keeps the code step when the step succeeded', () => {
    expect(leavesTheCodeStep(null)).toBe(false)
    expect(leavesTheCodeStep(undefined)).toBe(false)
  })

  it('does not read the registration expiry as its own', () => {
    expect(leavesTheCodeStep(AUTH_ERROR.SIGNUP_EXPIRED)).toBe(false)
  })
})
