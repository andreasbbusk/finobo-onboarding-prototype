import { BookMeetingRequest } from '@finobo/api-contracts/generated/zod'
import { describe, expect, it } from 'vitest'

import {
  BLANK_CONTACT,
  formatPhone,
  isCodeExpired,
  isCodePending,
  isPhoneValid,
  isPhoneVerified,
  localPhoneDigits,
  nameGaps,
  toMeetingRequest,
} from '../lib/contact'

describe('nameGaps', () => {
  const filled = {
    ...BLANK_CONTACT,
    firstName: 'Ane',
    lastName: 'Hansen',
    email: 'ane@example.dk',
    consent: true,
  }

  it('is empty for a complete name view', () => {
    expect(nameGaps(filled)).toEqual([])
  })

  it('names every field that keeps the view from continuing, in form order', () => {
    expect(nameGaps(BLANK_CONTACT)).toEqual(['firstName', 'lastName', 'email', 'consent'])
    expect(nameGaps({ ...filled, email: 'ane@', consent: false })).toEqual(['email', 'consent'])
  })

  it('ignores whitespace around the answers', () => {
    expect(nameGaps({ ...filled, firstName: '  Ane  ' })).toEqual([])
  })
})

describe('localPhoneDigits', () => {
  it.each([
    ['20 30 40 50', '20 30 40 50'],
    ['20 30 40 50 1', '20 30 40 50 '],
    ['203040501', '20304050'],
    ['2030-abc', '2030'],
    ['+45 20 30 40 50', '20304050'],
    ['0045 20304050', '20304050'],
    ['4520304050', '20304050'],
    ['+45 2030', '+45 2030'],
    ['0045 2030', '0045 2030'],
  ])('keeps "%s" as %s', (input, digits) => {
    expect(localPhoneDigits(input)).toBe(digits)
  })
})

describe('isPhoneValid', () => {
  it.each(['20304050', '20 30 40 50', '+45 20 30 40 50', '0045 20304050'])(
    'accepts %s',
    (phone) => {
      expect(isPhoneValid(phone)).toBe(true)
    },
  )

  it.each(['', '1234567', '10304050', '203040501', 'abcdefgh'])('rejects "%s"', (phone) => {
    expect(isPhoneValid(phone)).toBe(false)
  })
})

describe('isPhoneVerified', () => {
  const contact = { ...BLANK_CONTACT, phone: '20 30 40 50' }
  const now = 1_000_000
  const proof = { status: 'verified', phone: '+4520304050', expiresAt: now + 1 } as const

  it('holds for the number the code proved, however it is spaced', () => {
    expect(isPhoneVerified(contact, proof, now)).toBe(true)
  })

  it('stops holding once the number changes', () => {
    expect(isPhoneVerified({ ...contact, phone: '20304051' }, proof, now)).toBe(false)
  })

  it('stops holding once the proof expires', () => {
    expect(isPhoneVerified(contact, { ...proof, expiresAt: now }, now)).toBe(false)
  })

  it('does not hold for a code that was only sent', () => {
    expect(isPhoneVerified(contact, { ...proof, status: 'sent' }, now)).toBe(false)
    expect(isPhoneVerified(contact, { status: 'none' }, now)).toBe(false)
  })
})

describe('isCodePending', () => {
  const contact = { ...BLANK_CONTACT, phone: '20 30 40 50' }
  const sent = { status: 'sent', phone: '+4520304050', expiresAt: 0 } as const

  it('holds for a code sent to the number in the form, expired or not', () => {
    expect(isCodePending(contact, sent)).toBe(true)
    expect(isCodeExpired(sent, 1)).toBe(true)
  })

  it('does not hold for another number or a verified one', () => {
    expect(isCodePending({ ...contact, phone: '20304051' }, sent)).toBe(false)
    expect(isCodePending(contact, { ...sent, status: 'verified' })).toBe(false)
  })
})

describe('isCodeExpired', () => {
  it('holds once a sent code outlives its expiry', () => {
    const sent = { status: 'sent', phone: '+4520304050', expiresAt: 100 } as const
    expect(isCodeExpired(sent, 99)).toBe(false)
    expect(isCodeExpired(sent, 100)).toBe(true)
  })
})

describe('formatPhone', () => {
  it('spaces the local number in pairs that never wrap', () => {
    expect(formatPhone('+4512345678')).toBe('+45\u00a012\u00a034\u00a056\u00a078')
  })
})

describe('toMeetingRequest', () => {
  it('books with the answers the contact step accepted, whitespace and all', () => {
    const contact = {
      ...BLANK_CONTACT,
      firstName: ' Ane ',
      lastName: 'Hansen ',
      email: 'ane@example.dk ',
      consent: true,
    }
    const request = BookMeetingRequest.parse(toMeetingRequest(contact, '2026-11-02T10:00:00+01:00'))
    expect(request).toMatchObject({ firstName: 'Ane', lastName: 'Hansen', email: 'ane@example.dk' })
  })
})
