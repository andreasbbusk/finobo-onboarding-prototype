import type { GetMeetingSlotsResponse } from '@finobo/api-contracts/generated/client'

import type { SavedBooking } from '../onboarding.store'
import { ONBOARDING_ERROR, type OnboardingErrorCode, OnboardingRequestError } from './errors'

/** The kundeteam faces shown before a booking exists. One of them calls, so the picker names nobody. */
export const TEAM = [
  '/images/team/victor.webp',
  '/images/team/andreas.webp',
  '/images/team/dennis.webp',
] as const

// `BOOK_MEETING` is the fallback for any answer the table does not name, so its outcome is unknown too.
const MAY_BE_BOOKED: ReadonlySet<OnboardingErrorCode> = new Set([
  ONBOARDING_ERROR.BOOKING_IN_PROGRESS,
  ONBOARDING_ERROR.BOOKING_NOT_CONFIRMED,
  ONBOARDING_ERROR.BOOK_MEETING,
])

/** A failed booking that may still have booked the call. Every other failure booked nothing. */
export const mayBeBooked = (error: unknown) =>
  error instanceof OnboardingRequestError && MAY_BE_BOOKED.has(error.code)

export const isSlotTaken = (error: unknown) =>
  error instanceof OnboardingRequestError && error.code === ONBOARDING_ERROR.SLOT_TAKEN

export type BookingAttempt =
  | { kind: 'picking'; startsAt?: string }
  // The code boxes confirm the picked time, so another pick would book a time nobody confirmed.
  | { kind: 'confirming'; startsAt: string; mayHaveBooked: boolean }
  // Once an attempt may have booked, the times stay locked and only a retry of the picked one is
  // left: the API knows a repeat only at the same time, and books any time that does not overlap.
  | { kind: 'mayHaveBooked'; startsAt: string }

export const hasMaybeBooked = (attempt: BookingAttempt) =>
  attempt.kind === 'mayHaveBooked' || (attempt.kind === 'confirming' && attempt.mayHaveBooked)

export function afterCodeSent(attempt: BookingAttempt): BookingAttempt {
  if (attempt.kind === 'confirming' || !attempt.startsAt) return attempt
  return {
    kind: 'confirming',
    startsAt: attempt.startsAt,
    mayHaveBooked: attempt.kind === 'mayHaveBooked',
  }
}

export function afterBookError(attempt: BookingAttempt, error: unknown): BookingAttempt {
  const { startsAt } = attempt
  if (!startsAt) return attempt
  const unsettled = hasMaybeBooked(attempt) || mayBeBooked(error)
  if (unsettled) return { kind: 'mayHaveBooked', startsAt }
  return isSlotTaken(error) ? { kind: 'picking' } : { kind: 'picking', startsAt }
}

/** The whole calendar months from `from`'s month to `to`'s, which is the slots endpoint's `monthOffset`. */
export const monthOffset = (from: Date, to: Date) =>
  (to.getFullYear() - from.getFullYear()) * 12 + to.getMonth() - from.getMonth()

const dayKey = (date: Date, timeZone?: string) =>
  new Intl.DateTimeFormat('en-CA', { timeZone }).format(date)

/** The days with a free time, as local midnights for the calendar, earliest first. */
export function slotDays({ timeZone, slots }: GetMeetingSlotsResponse) {
  const keys = new Set(slots.map((slot) => dayKey(new Date(slot.startsAt), timeZone)))
  return [...keys].map((key) => {
    const [year = 0, month = 1, day = 1] = key.split('-').map(Number)
    return new Date(year, month - 1, day)
  })
}

/** The free times on a day the calendar picked, in the meeting's own zone. */
export function slotsOn({ timeZone, slots }: GetMeetingSlotsResponse, day: Date) {
  return slots.filter((slot) => dayKey(new Date(slot.startsAt), timeZone) === dayKey(day))
}

/** The booked call's weekday, date and time, read in the meeting's own zone. */
export function bookedTime({ booking, timeZone }: SavedBooking, locale: string) {
  const startsAt = new Date(booking.startsAt)
  const part = (options: Intl.DateTimeFormatOptions) =>
    new Intl.DateTimeFormat(locale, { ...options, timeZone }).format(startsAt)
  return {
    weekday: part({ weekday: 'long' }),
    date: part({ day: 'numeric', month: 'long' }),
    time: part({ hour: '2-digit', minute: '2-digit' }),
  }
}
