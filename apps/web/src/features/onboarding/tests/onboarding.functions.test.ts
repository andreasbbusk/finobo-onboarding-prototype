import { ApiError } from '@finobo/api-contracts/client'
import { describe, expect, it } from 'vitest'

import { ONBOARDING_ERROR } from '../lib/errors'
import {
  BOOK_MEETING_API_ERRORS,
  toActionError,
  VERIFY_OTP_API_ERRORS,
} from '../onboarding.functions'

describe('toActionError', () => {
  it('shows the enrich error, not an outage, when the provider has no such address', () => {
    const notFound = new ApiError(404, 'not_found', 'No property for that slug')
    expect(toActionError(notFound, ONBOARDING_ERROR.ENRICH_ADDRESS).error).toBe(
      ONBOARDING_ERROR.ENRICH_ADDRESS,
    )
  })

  it('keeps a bad gateway as an outage', () => {
    const outage = new ApiError(502, 'bad_gateway', 'Provider down')
    expect(toActionError(outage, ONBOARDING_ERROR.ENRICH_ADDRESS).error).toBe(
      ONBOARDING_ERROR.SERVICE_UNAVAILABLE,
    )
  })

  it.each([
    [
      new ApiError(400, 'bad_request', 'Invalid or expired verification code'),
      ONBOARDING_ERROR.INVALID_VERIFICATION_CODE,
    ],
    [new ApiError(429, 'too_many_requests', 'Too many attempts'), ONBOARDING_ERROR.RATE_LIMITED],
    [new ApiError(500, 'internal_error', 'Boom'), ONBOARDING_ERROR.VERIFY_OTP],
  ])('maps a failed verify to the code the step shows', (error, expected) => {
    expect(toActionError(error, ONBOARDING_ERROR.VERIFY_OTP, VERIFY_OTP_API_ERRORS).error).toBe(
      expected,
    )
  })

  it.each([
    [new ApiError(409, 'conflict', 'Slot taken'), ONBOARDING_ERROR.SLOT_TAKEN],
    [new ApiError(409, 'in_progress', 'Retry shortly'), ONBOARDING_ERROR.BOOKING_IN_PROGRESS],
    [new ApiError(504, 'not_confirmed', 'Unknown'), ONBOARDING_ERROR.BOOKING_NOT_CONFIRMED],
    [new ApiError(504, 'error', 'API request timed out'), ONBOARDING_ERROR.BOOKING_NOT_CONFIRMED],
    [new ApiError(502, 'bad_gateway', 'Nothing booked'), ONBOARDING_ERROR.SERVICE_UNAVAILABLE],
  ])('tells a booking that may exist apart from one that failed', (error, expected) => {
    expect(toActionError(error, ONBOARDING_ERROR.BOOK_MEETING, BOOK_MEETING_API_ERRORS).error).toBe(
      expected,
    )
  })

  it('reads a 403 on a booking as a lost phone proof, and on any other call as its own failure', () => {
    const refused = new ApiError(403, 'forbidden', 'Phone verification required')
    expect(
      toActionError(refused, ONBOARDING_ERROR.BOOK_MEETING, BOOK_MEETING_API_ERRORS).error,
    ).toBe(ONBOARDING_ERROR.PHONE_PROOF_REQUIRED)
    expect(toActionError(refused, ONBOARDING_ERROR.ACCEPT_ECONOMIC_CHECK).error).toBe(
      ONBOARDING_ERROR.ACCEPT_ECONOMIC_CHECK,
    )
  })
})
