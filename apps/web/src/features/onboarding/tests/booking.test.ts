import { describe, expect, it } from 'vitest'

import {
  afterBookError,
  afterCodeSent,
  type BookingAttempt,
  bookedTime,
  mayBeBooked,
  monthOffset,
  slotDays,
  slotsOn,
} from '../lib/booking'
import { ONBOARDING_ERROR, type OnboardingErrorCode, OnboardingRequestError } from '../lib/errors'

describe('booking', () => {
  it.each([
    [ONBOARDING_ERROR.BOOKING_IN_PROGRESS, true],
    [ONBOARDING_ERROR.BOOKING_NOT_CONFIRMED, true],
    [ONBOARDING_ERROR.BOOK_MEETING, true],
    [ONBOARDING_ERROR.SLOT_TAKEN, false],
    [ONBOARDING_ERROR.SERVICE_UNAVAILABLE, false],
    [ONBOARDING_ERROR.RATE_LIMITED, false],
  ])('reads %s as possibly booked: %s', (code, expected) => {
    expect(mayBeBooked(new OnboardingRequestError(code))).toBe(expected)
  })

  const copenhagen = {
    timeZone: 'Europe/Copenhagen',
    slots: [
      { startsAt: '2026-11-02T09:00:00+01:00', endsAt: '2026-11-02T09:20:00+01:00' },
      { startsAt: '2026-11-02T10:30:00+01:00', endsAt: '2026-11-02T10:50:00+01:00' },
      { startsAt: '2026-11-04T15:00:00+01:00', endsAt: '2026-11-04T15:20:00+01:00' },
    ],
  }

  it('lists each day with a free time once, earliest first', () => {
    expect(slotDays(copenhagen)).toEqual([new Date(2026, 10, 2), new Date(2026, 10, 4)])
  })

  it('lists no days for a month without free times', () => {
    expect(slotDays({ ...copenhagen, slots: [] })).toEqual([])
  })

  it('lists the times of the day the calendar picked', () => {
    const times = slotsOn(copenhagen, new Date(2026, 10, 2)).map((slot) => slot.startsAt)
    expect(times).toEqual(['2026-11-02T09:00:00+01:00', '2026-11-02T10:30:00+01:00'])
  })

  it('counts whole calendar months, across a year end', () => {
    const now = new Date(2026, 9, 30)
    expect(monthOffset(now, new Date(2026, 9, 1))).toBe(0)
    expect(monthOffset(now, new Date(2026, 10, 1))).toBe(1)
    expect(monthOffset(now, new Date(2027, 9, 1))).toBe(12)
  })

  describe('attempt', () => {
    const at = '2026-11-02T09:00:00+01:00'
    const picked: BookingAttempt = { kind: 'picking', startsAt: at }
    const held: BookingAttempt = { kind: 'mayHaveBooked', startsAt: at }

    it('confirms the picked time once a code is sent', () => {
      expect(afterCodeSent(picked)).toEqual({
        kind: 'confirming',
        startsAt: at,
        mayHaveBooked: false,
      })
    })

    it('keeps a possible booking through the code', () => {
      expect(afterCodeSent(held)).toEqual({ kind: 'confirming', startsAt: at, mayHaveBooked: true })
    })

    it('stays picking when no time was picked', () => {
      expect(afterCodeSent({ kind: 'picking' })).toEqual({ kind: 'picking' })
    })

    it.each([
      ['a possible booking', picked, ONBOARDING_ERROR.BOOKING_NOT_CONFIRMED, held],
      ['a taken time', picked, ONBOARDING_ERROR.SLOT_TAKEN, { kind: 'picking' }],
      ['a dropped call', picked, ONBOARDING_ERROR.SERVICE_UNAVAILABLE, picked],
      ['a missing proof', picked, ONBOARDING_ERROR.PHONE_PROOF_REQUIRED, picked],
      [
        'a refused code after a possible booking',
        { kind: 'confirming', startsAt: at, mayHaveBooked: true },
        ONBOARDING_ERROR.SERVICE_UNAVAILABLE,
        held,
      ],
      ['a conflict after a possible booking', held, ONBOARDING_ERROR.SLOT_TAKEN, held],
      [
        'a refused confirmed time',
        { kind: 'confirming', startsAt: at, mayHaveBooked: false },
        ONBOARDING_ERROR.SERVICE_UNAVAILABLE,
        picked,
      ],
    ] satisfies [string, BookingAttempt, OnboardingErrorCode, BookingAttempt][])(
      'settles %s',
      (_, attempt, code, expected) => {
        expect(afterBookError(attempt, new OnboardingRequestError(code))).toEqual(expected)
      },
    )
  })

  it('reads the booked time in the meeting zone, not the browser zone', () => {
    const saved = {
      timeZone: 'Europe/Copenhagen',
      booking: {
        outcome: 'booked' as const,
        startsAt: '2026-11-10T23:30:00Z',
        endsAt: '2026-11-10T23:50:00Z',
        consultant: null,
      },
    }
    expect(bookedTime(saved, 'da')).toEqual({
      weekday: 'onsdag',
      date: '11. november',
      time: '00.30',
    })
  })
})
