import { describe, expect, it } from 'vitest'

import { danishPhoneSchema, normalizeDanishPhone } from './phone'

describe('danishPhoneSchema', () => {
  it.each(['+4522334455', '+4531234567', '+4599999999'])('accepts canonical %s', (phone) => {
    expect(danishPhoneSchema.safeParse(phone).success).toBe(true)
  })

  it.each([
    ['aaaaaaaa', 'non-numeric'],
    ['22334455', 'national format without +45'],
    ['+4502334455', 'subscriber number starting with 0'],
    ['+4512345678', 'subscriber number starting with 1 (short-code range)'],
    ['+4522334455 9', 'trailing digits after 8'],
    ['+45223344556', 'nine digits'],
    ['+452233445', 'seven digits'],
    ['+4622334455', 'non-Danish country code'],
    ['0045 22334455', 'unnormalized 0045 prefix'],
  ])('rejects %s (%s)', (phone) => {
    expect(danishPhoneSchema.safeParse(phone).success).toBe(false)
  })
})

describe('normalizeDanishPhone', () => {
  it.each([
    ['22334455', '+4522334455'],
    ['22 33 44 55', '+4522334455'],
    ['22-33-44-55', '+4522334455'],
    ['0045 22334455', '+4522334455'],
    ['004522334455', '+4522334455'],
    ['4522334455', '+4522334455'],
    ['+45 22 33 44 55', '+4522334455'],
    ['+4522334455', '+4522334455'],
  ])('normalizes %s to %s', (input, expected) => {
    expect(normalizeDanishPhone(input)).toBe(expected)
  })

  it('passes garbage through for the schema to reject', () => {
    const garbage = normalizeDanishPhone('not a phone')
    expect(garbage).toBe('notaphone')
    expect(danishPhoneSchema.safeParse(garbage).success).toBe(false)
  })
})
