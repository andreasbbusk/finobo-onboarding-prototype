import { describe, expect, it } from 'vitest'

import {
  getAccessTokenOverride,
  hasAccessTokenOverride,
  runWithAccessToken,
} from '../access-token-override'

describe('runWithAccessToken', () => {
  it('exposes the override inside the callback', () => {
    const token = runWithAccessToken('fresh-token', () => getAccessTokenOverride())
    expect(token).toBe('fresh-token')
    expect(hasAccessTokenOverride()).toBe(false)
  })

  it('treats null as an explicit empty token for this request', () => {
    const token = runWithAccessToken(null, () => getAccessTokenOverride())
    expect(token).toBeUndefined()
    expect(runWithAccessToken(null, () => hasAccessTokenOverride())).toBe(true)
  })
})
