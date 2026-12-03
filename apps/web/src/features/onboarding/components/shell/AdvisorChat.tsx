import { cn, enter } from '@finobo/ui'
import { motion } from 'motion/react'
import { useEffect, useRef } from 'react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { useGlideHeight } from '../../hooks/use-glide-height'

const KEEPS_FOCUS = 'input, textarea, select, [contenteditable], [role="radio"], [role="checkbox"]'

interface AdvisorChatProps {
  message: string
  /** Changes when the step changes, which moves focus to the new heading. */
  focusKey: string
  /** A part of `message` set large, such as the figure the advisor names. */
  emphasis?: string
  /** Hides the message, and its live-region copy, from session replays. */
  masked?: boolean
  longSubline?: boolean
  className?: string
}

/** From lg the first sentence is the headline and the rest the subline, so every message needs two. Each part keeps its own spacing, so below lg the two read as the one message they are. */
function splitHeadline(message: string) {
  const parts = Array.from(
    new Intl.Segmenter(getLocale(), { granularity: 'sentence' }).segment(message),
    ({ segment }) => segment,
  )
  return [parts[0] ?? '', parts.slice(1).join('')] as const
}

export function AdvisorChat({
  message,
  focusKey,
  emphasis,
  masked,
  longSubline,
  className,
}: AdvisorChatProps) {
  // The bubble grows or shrinks to fit the next message while it fades in. From lg there is no bubble,
  // only a headline, and text does not change height there: it fades.
  const headingRef = useGlideHeight<HTMLHeadingElement>(
    window.matchMedia('(width >= 64rem)').matches ? null : message,
  )
  const previousFocusKey = useRef(focusKey)
  // Written straight to the DOM: what it says depends on focus at effect time, not on render.
  const liveRef = useRef<HTMLParagraphElement>(null)

  useEffect(() => {
    if (previousFocusKey.current === focusKey) return
    previousFocusKey.current = focusKey
    const live = liveRef.current
    // A message can change under someone's hands, such as the one that says the loan is ready
    // while its last number is typed. Moving focus then ends their typing after one digit.
    if (document.activeElement?.matches(KEEPS_FOCUS)) {
      if (live) live.textContent = message
      return
    }
    if (live) live.textContent = ''
    headingRef.current?.focus({ preventScroll: true })
  }, [focusKey, message])
  const [headline, subline] = splitHeadline(message)

  return (
    <div className={cn(className, masked && 'ph-no-capture')}>
      <p ref={liveRef} className="sr-only" aria-live="polite" />
      <motion.div
        key={focusKey}
        data-advisor-portrait
        className="flex items-center gap-2 lg:gap-4"
        initial={{ opacity: 0 }}
        animate={{ opacity: 1, transition: enter }}
      >
        <img
          src="/images/advisor.webp"
          alt={m.onboarding_advisor_name()}
          width={36}
          height={36}
          className="size-9 shrink-0 rounded-full lg:border-3 lg:border-card lg:shadow-card lg:size-12"
        />
        <p className="text-small text-muted-foreground lg:text-small lg:text-foreground font-medium lg:font-semibold">
          {m.onboarding_advisor_writes({ name: m.onboarding_advisor_name() })}
        </p>
      </motion.div>
      {/* No layout animation: the bubble resizes in the same frame the step remounts, so they move as one.
          From lg the bubble is gone and the message is a headline, with its remaining sentences below it. */}
      <h2
        ref={headingRef}
        tabIndex={-1}
        className="bg-card text-body text-foreground lg:font-heading lg:text-h2 relative mt-2 rounded-2xl rounded-tl-sm p-4 text-pretty outline-none lg:text-balance lg:mt-3 lg:rounded-none lg:bg-transparent lg:p-0 lg:leading-9 lg:font-bold lg:tracking-tight"
      >
        <motion.span
          key={message}
          data-advisor-message
          className="block"
          initial={{ opacity: 0 }}
          // The step's own entrance, so a new line arrives with the page. A line that stays fades back the same way.
          animate={{ opacity: 1, transition: enter }}
        >
          <Emphasised message={headline} emphasis={emphasis} />
          {subline && (
            <span
              className={cn(
                longSubline ? 'lg:max-w-140' : '',
                'lg:text-body lg:text-ink-muted lg:mt-3 lg:block lg:leading-6 lg:font-medium lg:tracking-normal',
              )}
            >
              <Emphasised message={subline} emphasis={emphasis} />
            </span>
          )}
        </motion.span>
      </h2>
    </div>
  )
}

function Emphasised({ message, emphasis }: { message: string; emphasis?: string }) {
  const at = emphasis ? message.indexOf(emphasis) : -1
  if (!emphasis || at < 0) return message
  return (
    <>
      {message.slice(0, at)}
      {/* leading-none keeps the larger figure from stretching its line. */}
      <strong className="font-heading text-h5 text-foreground font-bold leading-none tabular-nums lg:text-[length:inherit] lg:leading-[inherit]">
        {emphasis}
      </strong>
      {message.slice(at + emphasis.length)}
    </>
  )
}
