import { Button, easeOutStrong, Skeleton } from '@finobo/ui'
import { ArrowDown, Check } from 'lucide-react'
import { animate, motion, useReducedMotion } from 'motion/react'
import { useEffect, useRef, useState } from 'react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { bookedTime } from '../../../lib/booking'
import type { ResultHero as Hero } from '../../../lib/result'
import { heroLead, heroTrail, kroner, secondaryTrail } from '../../../lib/result-copy'
import { type SavedBooking, useOnboardingStore } from '../../../onboarding.store'

const STAGGER_S = 0.09

// Inherits "hidden" and "visible" from the step area, so the lines rise one after another as it fades in.
const container = { hidden: {}, visible: { transition: { staggerChildren: STAGGER_S } } }
const line = {
  hidden: { opacity: 0, y: 8 },
  visible: { opacity: 1, y: 0, transition: { duration: 0.45, ease: easeOutStrong } },
} as const
// The ask answers the figure, so it follows the count quickly rather than at the lines' pace.
const ask = {
  hidden: line.hidden,
  visible: { ...line.visible, transition: { duration: 0.25, ease: easeOutStrong } },
} as const

const headline =
  'font-heading text-h3 text-foreground lg:text-h2 text-balance font-semibold leading-8 tracking-tight lg:leading-10'

export function ResultHero({ hero, onBook }: { hero: Hero; onBook: () => void }) {
  const locale = getLocale()
  const reducedMotion = useReducedMotion()
  const [counted, setCounted] = useState(false)
  // The ask waits for the count, so the number lands first: the figure is the page's peak, and the
  // ask its consequence. Nothing counts without a figure or with reduced motion.
  const showCta = counted || reducedMotion || hero.kind !== 'figure'
  const heading = useRef<HTMLHeadingElement>(null)
  const booked = useOnboardingStore((state) => state.booking)

  // No advisor speaks on this step, so the page's heading takes focus and a screen reader starts here.
  useEffect(() => heading.current?.focus({ preventScroll: true }), [])

  // The user's own situation, per PLAT-694. "With you" has no purpose to picture.
  const illustration = hero.kind === 'figure' ? hero.purpose : hero.kind === 'move' ? 'move' : null

  return (
    <motion.section
      variants={container}
      className="flex flex-col gap-4 lg:flex-row lg:items-center lg:justify-between"
    >
      {/* The container the amount sizes against; flex-1 because a size container has no content width of its own. */}
      <div className="@container flex min-w-0 flex-col gap-4 lg:flex-1 lg:gap-6">
        {hero.kind === 'figure' ? (
          <>
            <h1 ref={heading} tabIndex={-1} className="flex flex-col outline-none">
              <motion.span variants={line} className={headline}>
                {heroLead(hero.primary)}
              </motion.span>{' '}
              <CountUp amount={hero.primary.amount} onCounted={setCounted} />{' '}
              <motion.span variants={line} className={headline}>
                {heroTrail(hero.purpose, hero.primary)}
              </motion.span>
            </h1>
            {hero.secondary && (
              <motion.p variants={line} className="text-body text-ink-muted text-pretty">
                {m.onboarding_result_secondary_lead()}{' '}
                <strong className="text-foreground font-bold">
                  {kroner(hero.secondary.amount, locale)}
                </strong>{' '}
                {secondaryTrail(hero.purpose, hero.secondary)}
              </motion.p>
            )}
          </>
        ) : (
          <div className="flex flex-col gap-4">
            <h1 ref={heading} tabIndex={-1} className="flex flex-col gap-1 outline-none">
              <motion.span variants={line} className={headline}>
                {(hero.kind === 'move'
                  ? m.onboarding_result_move_lead
                  : m.onboarding_result_with_you_lead)()}
              </motion.span>{' '}
              <motion.span
                variants={line}
                className="font-heading text-foreground text-h1 text-balance font-extrabold leading-[1.1] tracking-tight"
              >
                {(hero.kind === 'move'
                  ? m.onboarding_result_move_title
                  : m.onboarding_result_with_you_title)()}
              </motion.span>
            </h1>
            <motion.p variants={line} className="text-body text-ink-muted text-pretty">
              {(hero.kind === 'move'
                ? m.onboarding_result_move_body
                : m.onboarding_result_with_you_body)()}
            </motion.p>
          </div>
        )}
        {/* Space is kept while hidden, so the page does not jump when the button appears. */}
        <motion.div
          variants={ask}
          initial="hidden"
          animate={showCta ? 'visible' : 'hidden'}
          inert={!showCta}
          className="flex flex-col sm:items-start"
        >
          {booked ? (
            <BookedLine {...booked} />
          ) : (
            <Button size="lg" className="w-full sm:w-auto" onClick={onBook}>
              {m.onboarding_result_cta()}
              <ArrowDown aria-hidden className="size-4.5" />
            </Button>
          )}
        </motion.div>
      </div>
      {illustration && (
        <motion.img
          variants={line}
          src={`/images/purpose/${illustration}.webp`}
          alt=""
          width={840}
          height={360}
          className="w-full lg:w-1/2 lg:shrink-0"
        />
      )}
    </motion.section>
  )
}

/** Stands in for the ask once a call is booked, so the page no longer asks for a time it has. */
function BookedLine(saved: SavedBooking) {
  const { weekday, date, time } = bookedTime(saved, getLocale())
  // The API answers without a consultant when it could not read who took the meeting.
  const name = saved.booking.consultant?.firstName

  return (
    <div className="bg-surface mt-3 flex max-w-full items-start gap-3 rounded-2xl px-4 py-3.5">
      {/* Top-aligned so a wrapped name keeps the check by its first line; mt-1.5 centres it on the usual two lines. */}
      <span className="bg-sage mt-1.5 flex size-8 shrink-0 items-center justify-center rounded-full text-white">
        <Check aria-hidden className="size-4" strokeWidth={3} />
      </span>
      <div className="flex min-w-0 flex-col break-words">
        <span className="text-body text-foreground font-semibold">
          {name
            ? m.onboarding_result_booked_header({ name, weekday, time })
            : m.onboarding_result_booked_header_team({ weekday, time })}
        </span>
        <span className="text-small text-ink-muted">
          {m.onboarding_result_booked_header_date({ date })}
        </span>
      </div>
    </div>
  )
}

/** Holds the hero's lines and button while the calculation is out, so the page keeps its shape. */
export function ResultHeroSkeleton() {
  return (
    <div role="status" className="flex flex-col gap-4 lg:gap-6">
      <span className="sr-only">{m.onboarding_result_loading()}</span>
      <Skeleton className="bg-rule h-8 w-4/5 lg:h-10" />
      <Skeleton className="bg-rule h-14 w-3/5" />
      <Skeleton className="bg-rule h-8 w-2/3" />
      {/* Sized by the button's own label and padding, so it holds the button's width. */}
      <Skeleton className="bg-rule min-h-12 w-full rounded-pill px-8 py-3 text-base sm:w-fit">
        <span className="invisible">{m.onboarding_result_cta()}</span>
      </Skeleton>
    </div>
  )
}

/**
 * The largest size at which the amount and "kr." fit the text column on one line, capped at the
 * display role. Measured in Montserrat ExtraBold with tracking-tight: a tabular digit is 0.675em,
 * a separator 0.237em, and "kr." at 0.4em is 0.534em. Rounded up so the line never wraps.
 */
function amountFontSize(formatted: string) {
  const digits = formatted.replace(/\D/g, '').length
  const ems = digits * 0.68 + (formatted.length - digits) * 0.24 + 0.55
  // 0.5rem is the gap-2 before "kr.".
  return `min(var(--text-display), calc((100cqi - 0.5rem) / ${ems}))`
}

function CountUp({ amount, onCounted }: { amount: number; onCounted: (counted: boolean) => void }) {
  const number = useRef<HTMLSpanElement>(null)
  const reducedMotion = useReducedMotion()
  const locale = getLocale()

  // Writes each frame straight to the node, so the count re-renders nothing and Intl groups every size.
  useEffect(() => {
    const node = number.current
    if (!node || reducedMotion) return
    const format = new Intl.NumberFormat(locale)
    const count = animate(0, amount, {
      duration: 0.7,
      delay: 0.15,
      ease: easeOutStrong,
      onUpdate: (value) => (node.textContent = format.format(Math.round(value))),
      onComplete: () => onCounted(true),
    })
    return () => count.stop()
  }, [amount, locale, reducedMotion, onCounted])

  const formatted = new Intl.NumberFormat(locale).format(amount)

  return (
    <motion.span
      variants={line}
      style={{ fontSize: amountFontSize(formatted) }}
      className="font-heading text-foreground flex min-w-0 items-baseline gap-2 tabular-nums font-extrabold leading-[1.1] tracking-tight"
    >
      {/* The final amount, invisible, holds the width, so "kr." stays put while the digits count up. */}
      <span aria-hidden className="inline-grid">
        <span className="invisible col-start-1 row-start-1">{formatted}</span>
        {/* Starts at 0 when it counts, so the full amount never flashes before the count begins. */}
        <span ref={number} className="col-start-1 row-start-1 text-right">
          {new Intl.NumberFormat(locale).format(reducedMotion ? amount : 0)}
        </span>
      </span>
      {/* em, so "kr." keeps its proportion to the amount at every size. */}
      <span aria-hidden className="text-[0.4em] font-bold">
        kr.
      </span>
      <span className="sr-only">{kroner(amount, locale)}</span>
    </motion.span>
  )
}
