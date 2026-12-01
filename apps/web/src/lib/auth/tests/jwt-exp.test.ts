import { describe, expect, it } from 'vitest'

import { getJwtExp, isExpiringSoon } from '../jwt-exp'

function tokenWithExp(exp: number): string {
  const payload = Buffer.from(JSON.stringify({ exp })).toString('base64url')
  return `header.${payload}.sig`
}

describe('getJwtExp', () => {
  it('reads exp from a JWT payload', () => {
    expect(getJwtExp(tokenWithExp(1_700_000_000))).toBe(1_700_000_000)
  })

  it('returns null for a malformed token', () => {
    expect(getJwtExp('not-a-jwt')).toBeNull()
    expect(getJwtExp('a.b')).toBeNull()
    expect(getJwtExp('a.%%% .c')).toBeNull()
  })
})

describe('isExpiringSoon', () => {
  it('treats a missing exp as expiring', () => {
    const payload = Buffer.from(JSON.stringify({ sub: 'x' })).toString('base64url')
    expect(isExpiringSoon(`h.${payload}.s`)).toBe(true)
  })

  it('is true when exp is within the skew window', () => {
    const exp = Math.floor(Date.now() / 1000) + 30
    expect(isExpiringSoon(tokenWithExp(exp))).toBe(true)
  })

  it('is false when exp is well in the future', () => {
    const exp = Math.floor(Date.now() / 1000) + 3_600
    expect(isExpiringSoon(tokenWithExp(exp))).toBe(false)
  })
})
