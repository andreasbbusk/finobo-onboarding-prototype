import {
  Avatar,
  AvatarFallback,
  AvatarImage,
  Button,
  Calendar,
  CALENDAR_LOCALES,
  Card,
  easeOutStrong,
  ErrorText,
  ScrollArea,
} from '@finobo/ui'
import { normalizeDanishPhone } from '@finobo/api-contracts/shared'
import { useMutation, useQuery } from '@tanstack/react-query'
import { ShieldCheck, UserRound } from 'lucide-react'
import { motion } from 'motion/react'
import { useEffect, useId, useLayoutEffect, useRef, useState } from 'react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import {
  afterBookError,
  afterCodeSent,
  bookedTime,
  type BookingAttempt,
  hasMaybeBooked,
  isSlotTaken,
  TEAM,
  monthOffset,
  slotDays,
  slotsOn,
} from '../../../lib/booking'
import { expiresAt, formatPhone, isPhoneVerified, toMeetingRequest } from '../../../lib/contact'
import {
  ONBOARDING_ERROR,
  onboardingErrorMessage,
  OnboardingRequestError,
} from '../../../lib/errors'
import { type BookingPlacement, trackCalendarViewed } from '../../../lib/tracking'
import { type SavedBooking, useOnboardingStore } from '../../../onboarding.store'
import { bookCall, meetingSlotsQuery, sendCode } from '../../../onboarding.queries'
import { CodeView } from '../contact/CodeView'

const startOfMonth = (date: Date) => new Date(date.getFullYear(), date.getMonth(), 1)

const sameDay = (a: Date, b: Date) => a.toDateString() === b.toDateString()

const cardTitle =
  'font-heading text-h3 text-foreground text-balance font-bold leading-8 tracking-tight'

const INTRO = {
  figure: [m.onboarding_result_booking_title, m.onboarding_result_booking_body],
  withYou: [m.onboarding_result_booking_title_with_you, m.onboarding_result_booking_body_with_you],
  declined: [m.onboarding_result_booking_title_declined, m.onboarding_result_booking_body_declined],
} as const

export function BookingCard({ intro }: { intro: keyof typeof INTRO }) {
  const locale = getLocale()
  const timesHeadingId = useId()
  const contact = useOnboardingStore((state) => state.contact)
  const booked = useOnboardingStore((state) => state.booking)
  const setBooking = useOnboardingStore((state) => state.setBooking)
  const placement = useOnboardingStore((state): BookingPlacement =>
    state.economicCheck === 'declined' ? 'result_no' : 'result_yes',
  )
  const showsPicker = !booked
  useEffect(() => {
    if (showsPicker) trackCalendarViewed(placement)
  }, [showsPicker, placement])
  const setPhoneProof = useOnboardingStore((state) => state.setPhoneProof)
  const phone = normalizeDanishPhone(contact.phone)
  // shortcut: months count in the browser's zone and the API's in Copenhagen; derive them in the
  // meeting's zone if leads book from abroad.
  const [currentMonth] = useState(() => startOfMonth(new Date()))
  const [chosenMonth, setChosenMonth] = useState<Date>()
  const firstMonth = useQuery(meetingSlotsQuery(0))
  // Late in a month the current one can have no times left, so the calendar opens on the next.
  const month =
    chosenMonth ??
    (firstMonth.data?.slots.length === 0
      ? new Date(currentMonth.getFullYear(), currentMonth.getMonth() + 1, 1)
      : currentMonth)
  const slots = useQuery(meetingSlotsQuery(monthOffset(currentMonth, month)))
  const meetingSlots = slots.data
  const freeDays = meetingSlots ? slotDays(meetingSlots) : []
  const [pickedDay, setPickedDay] = useState<Date>()
  // The first free day stands until the user picks one that is free in the shown month.
  const day = freeDays.find((free) => pickedDay && sameDay(free, pickedDay)) ?? freeDays[0]
  const [attempt, setAttempt] = useState<BookingAttempt>({ kind: 'picking' })
  const { startsAt } = attempt
  // Asked for a day and time from the first press with none, not before.
  const [tried, setTried] = useState(false)
  // The proof lives an hour and expires by the clock, so a press that finds it gone sends the code
  // instead of a booking; a booking the API refuses anyway (the cookie, not the clock) does the same.
  const send = useMutation({
    mutationFn: sendCode,
    onSuccess: ({ expiresInSeconds }) => {
      setPhoneProof({ status: 'sent', phone, expiresAt: expiresAt(expiresInSeconds) })
      setAttempt(afterCodeSent)
    },
  })
  const book = useMutation({
    mutationFn: async ({
      startsAt,
      timeZone,
    }: {
      startsAt: string
      timeZone: string
      from: BookingAttempt
    }) => ({
      booking: await bookCall({
        ...toMeetingRequest(contact, startsAt),
        placement,
      }),
      timeZone,
    }),
    onSuccess: setBooking,
    onError: (error, { from }) => {
      const next = afterBookError(from, error)
      setAttempt(next)
      if (
        error instanceof OnboardingRequestError &&
        error.code === ONBOARDING_ERROR.PHONE_PROOF_REQUIRED
      ) {
        // Cleared, or a failed send leaves a proof that looks valid and every press loops 403 then send.
        setPhoneProof({ status: 'none' })
        send.mutate(phone)
      } else if (next.kind === 'picking' && !next.startsAt) void slots.refetch()
    },
  })
  // The API answers `conflict` for every time that overlaps an unconfirmed meeting, so after a
  // possible booking a conflict settles nothing, and a retry never will.
  const unresolved = hasMaybeBooked(attempt) && isSlotTaken(book.error)
  const locked = book.isPending || attempt.kind !== 'picking'
  const timeOfDay = new Intl.DateTimeFormat(locale, {
    hour: '2-digit',
    minute: '2-digit',
    timeZone: meetingSlots?.timeZone,
  })
  // A new pick drops the last booking's error, which spoke about the time it was for.
  const pickTime = (next?: string) => {
    setAttempt({ kind: 'picking', startsAt: next })
    book.reset()
    send.reset()
  }

  if (booked) {
    return (
      <Card className="p-6 lg:p-8">
        <BookedView {...booked} justBooked={book.isSuccess} />
      </Card>
    )
  }

  return (
    <Card className="flex flex-col gap-6 p-6 lg:gap-8 lg:p-8">
      {/* Desktop: the team sits beside the words, so the calendar starts higher on the page. */}
      <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between lg:gap-8">
        <div className="flex flex-col gap-3 lg:flex-1">
          <h2 className={cardTitle}>{INTRO[intro][0]()}</h2>
          <p className="text-body text-ink-muted text-pretty">{INTRO[intro][1]()}</p>
        </div>
        <TeamRow />
      </div>

      {/* Desktop: the times sit beside the calendar, so day and time are picked in one view. */}
      <div className="border-rule flex flex-col gap-6 lg:grid lg:grid-cols-[minmax(0,1fr)_minmax(0,20rem)] lg:items-start lg:gap-12 lg:border-t lg:pt-8">
        <Calendar
          size="lg"
          mode="single"
          required
          captionLayout="label"
          showOutsideDays={false}
          locale={CALENDAR_LOCALES[locale]}
          selected={day}
          onSelect={(next) => {
            setPickedDay(next)
            pickTime(undefined)
          }}
          month={month}
          onMonthChange={(next) => {
            setChosenMonth(next)
            setPickedDay(undefined)
            pickTime(undefined)
          }}
          startMonth={currentMonth}
          endMonth={new Date(currentMonth.getFullYear(), currentMonth.getMonth() + 12, 1)}
          disableNavigation={locked}
          disabled={
            meetingSlots && !locked ? (date) => !freeDays.some((free) => sameDay(free, date)) : true
          }
          modifiers={{ available: freeDays }}
        />

        <div className="flex flex-col gap-6">
          {slots.error && <ErrorText role="alert">{onboardingErrorMessage(slots.error)}</ErrorText>}
          {day && meetingSlots && (
            <div className="border-rule flex flex-col gap-3 border-t pt-5 lg:border-t-0 lg:pt-0">
              <div className="flex flex-col">
                <h3
                  id={timesHeadingId}
                  className="font-heading text-h5 text-foreground font-semibold first-letter:uppercase"
                >
                  {new Intl.DateTimeFormat(locale, {
                    weekday: 'long',
                    day: 'numeric',
                    month: 'long',
                  }).format(day)}
                </h3>
                <span className="text-small text-ink-muted">
                  {m.onboarding_result_booking_duration()}
                </span>
              </div>
              <ScrollArea
                key={day.toDateString()}
                aria-labelledby={timesHeadingId}
                // Rows are min-h-12 plus gap-3 under p-1: mobile shows three rows and 16px of the fourth, as V5 does; desktop five and a half.
                className="max-h-50 lg:max-h-83"
              >
                {/* p-1 keeps the focus ring inside the clipping viewport. pr-4 is the thumb's gutter, so it doesn't cover the right column. */}
                <div className="grid grid-cols-2 gap-3 p-1 pr-4">
                  {slotsOn(meetingSlots, day).map((slot) => (
                    <Button
                      key={slot.startsAt}
                      variant={slot.startsAt === startsAt ? 'secondary' : 'outline'}
                      className="min-h-12"
                      aria-pressed={slot.startsAt === startsAt}
                      disabled={locked}
                      onClick={() => pickTime(slot.startsAt)}
                    >
                      {timeOfDay.format(new Date(slot.startsAt))}
                    </Button>
                  ))}
                </div>
              </ScrollArea>
            </div>
          )}

          {attempt.kind === 'confirming' ? (
            <div className="flex flex-col gap-4">
              <p className="ph-no-capture text-body text-ink-muted text-pretty">
                {m.onboarding_result_booking_reverify_body({ phone: formatPhone(phone) })}
              </p>
              <CodeView
                phone={phone}
                mode={{ kind: 'renew' }}
                // The code was the last thing the booking waited for, so the lead does not press Book again.
                onVerified={() => {
                  if (meetingSlots) {
                    book.mutate({
                      startsAt: attempt.startsAt,
                      timeZone: meetingSlots.timeZone,
                      from: attempt,
                    })
                  }
                }}
              />
            </div>
          ) : (
            <>
              <Button
                size="lg"
                disabled={unresolved}
                pending={book.isPending || send.isPending}
                pendingLabel={send.isPending ? m.onboarding_contact_sending() : m.loading()}
                onClick={() => {
                  if (!startsAt || !meetingSlots) return setTried(true)
                  // Read at the press, not the render: the proof may have run out since.
                  if (!isPhoneVerified(contact, useOnboardingStore.getState().phoneProof)) {
                    send.mutate(phone)
                    return
                  }
                  book.mutate({ startsAt, timeZone: meetingSlots.timeZone, from: attempt })
                }}
              >
                {startsAt
                  ? m.onboarding_result_booking_confirm_time({
                      time: timeOfDay.format(new Date(startsAt)),
                    })
                  : day
                    ? m.onboarding_result_booking_confirm()
                    : m.onboarding_result_booking_pick_day()}
              </Button>
              <ErrorText>
                {tried && !startsAt ? m.onboarding_result_booking_time_required() : undefined}
              </ErrorText>
              {send.error && (
                <ErrorText role="alert">{onboardingErrorMessage(send.error)}</ErrorText>
              )}
              {book.error && !send.error && (
                <ErrorText role="alert">
                  {unresolved
                    ? m.onboarding_result_booking_unresolved()
                    : onboardingErrorMessage(book.error)}
                </ErrorText>
              )}
            </>
          )}
        </div>
      </div>

      <IndependentNote />
    </Card>
  )
}

function BookedView({
  booking,
  timeZone,
  justBooked,
}: SavedBooking & {
  /** False after a refresh, where the page should not jump to the card. */
  justBooked: boolean
}) {
  const title = useRef<HTMLHeadingElement>(null)

  // The picker was taller, so a tap on its confirm leaves the page scrolled past this card.
  // Takes focus from the confirm button, which is gone, and brings the title back into view.
  useLayoutEffect(() => {
    const node = title.current
    if (!node || !justBooked) return
    node.focus({ preventScroll: true })
    node.scrollIntoView({
      block: 'nearest',
      behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth',
    })
  }, [justBooked])

  return (
    // The root MotionConfig drops the rise under reduced motion and keeps the fade.
    <motion.div
      initial={{ opacity: 0, y: 6 }}
      animate={{ opacity: 1, y: 0 }}
      transition={{ duration: 0.3, ease: easeOutStrong }}
      className="flex flex-col gap-6"
    >
      <div className="flex flex-col gap-3">
        {/* scroll-mt clears the sticky header and the card's own padding. */}
        <h2 ref={title} tabIndex={-1} className={`${cardTitle} scroll-mt-30 outline-none`}>
          {m.onboarding_result_booked_title()}
        </h2>
        <p className="text-body text-ink-muted text-pretty first-letter:uppercase">
          {m.onboarding_result_booked_when(bookedTime({ booking, timeZone }, getLocale()))}
          <br />
          {m.onboarding_result_booked_body()}
        </p>
      </div>
      <IndependentNote />
    </motion.div>
  )
}

// One tone per face whose photo fails to load, so the icons don't read as copies.
const TEAM_FALLBACKS = [
  'bg-sage-wash text-sage',
  'bg-rule text-ink-muted',
  'bg-sage-wash text-sage',
]

function TeamRow() {
  return (
    <div className="flex flex-col gap-2 pt-3 lg:shrink-0 lg:pt-0">
      <div className="flex shrink-0 items-center">
        {TEAM.map((photo, index) => (
          // Each face overlaps the one before it; the ring cuts it out of its neighbour.
          <Avatar key={index} size="md" className="border-surface border-2 not-first:-ml-3">
            <AvatarImage src={photo} alt="" />
            <AvatarFallback className={TEAM_FALLBACKS[index]}>
              <UserRound aria-hidden className="size-5" />
            </AvatarFallback>
          </Avatar>
        ))}
      </div>
      <div className="flex flex-col">
        <span className="text-body text-foreground font-semibold">
          {m.onboarding_result_team_title()}
        </span>
        <span className="text-small text-ink-muted">{m.onboarding_result_team_body()}</span>
      </div>
    </div>
  )
}

function IndependentNote() {
  return (
    <p className="text-small text-foreground flex items-center justify-center gap-2 font-semibold">
      <ShieldCheck aria-hidden className="text-sage size-4.5" />
      {m.onboarding_result_booking_independent()}
    </p>
  )
}
