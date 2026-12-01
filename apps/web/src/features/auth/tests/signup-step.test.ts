import { describe, expect, it } from 'vitest'

import { AUTH_ERROR } from '../lib/auth-error-codes'
import { leavesTheCodeStep } from '../lib/signup-step'

describe('leavesTheCodeStep', () => {
  it('ends the code step for an expired flow', () => {
    expect(leavesTheCodeStep(AUTH_ERROR.SIGNUP_EXPIRED)).toBe(true)
  })

  it.each([
    AUTH_ERROR.INVALID_SIGNUP_CODE,
    AUTH_ERROR.RATE_LIMITED,
    AUTH_ERROR.SERVICE_UNAVAILABLE,
    AUTH_ERROR.VERIFY_EMAIL_FAILED,
  ])('keeps the code step for %s, which the customer can retry', (error) => {
    expect(leavesTheCodeStep(error)).toBe(false)
  })

  it('keeps the code step when the step succeeded', () => {
    expect(leavesTheCodeStep(null)).toBe(false)
    expect(leavesTheCodeStep(undefined)).toBe(false)
  })
})
