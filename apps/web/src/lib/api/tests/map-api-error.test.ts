import { describe, expect, it } from 'vitest'

import { ApiError } from '@finobo/api-contracts/client'
import { mapApiError } from '../action-result'

describe('mapApiError', () => {
  it('maps a known ApiError code through the table', () => {
    const error = new ApiError(429, 'too_many_requests', 'slow down')
    expect(mapApiError(error, 'fallback', { too_many_requests: 'rate_limited' })).toBe(
      'rate_limited',
    )
  })

  it('falls back when the ApiError code is not in the table', () => {
    const error = new ApiError(400, 'validation_error', 'bad input')
    expect(mapApiError(error, 'send_otp', {})).toBe('send_otp')
  })

  it('falls back for non-ApiError values', () => {
    expect(mapApiError(new Error('network'), 'fallback', {})).toBe('fallback')
  })
})
