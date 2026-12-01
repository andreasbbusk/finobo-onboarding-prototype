import { describe, expect, it } from 'vitest'

import { sanitizeInternalPath } from '../request-origin'

describe('sanitizeInternalPath', () => {
  it('keeps a same-origin path', () => {
    expect(sanitizeInternalPath('/dashboard')).toBe('/dashboard')
  })

  it('keeps a path with a query string', () => {
    expect(sanitizeInternalPath('/onboarding?step=1a')).toBe('/onboarding?step=1a')
  })

  it('rejects protocol-relative and absolute URLs', () => {
    expect(sanitizeInternalPath('//evil.example/phish')).toBe('/dashboard')
    expect(sanitizeInternalPath('https://evil.example/phish')).toBe('/dashboard')
    expect(sanitizeInternalPath('/login?next=https://evil.example')).toBe('/dashboard')
  })

  it('rejects missing, empty, and non-path values', () => {
    expect(sanitizeInternalPath(null)).toBe('/dashboard')
    expect(sanitizeInternalPath('')).toBe('/dashboard')
    expect(sanitizeInternalPath('dashboard', '/login')).toBe('/login')
  })

  it('rejects backslashes', () => {
    expect(sanitizeInternalPath('/dash\\board')).toBe('/dashboard')
  })
})
