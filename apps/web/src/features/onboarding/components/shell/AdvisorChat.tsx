import { cn, softExit } from '@finobo/ui'
import { motion } from 'motion/react'
import { useEffect, useRef } from 'react'

import * as m from '~/paraglide/messages.js'

const KEEPS_FOCUS = 'input, textarea, select, [contenteditable], [role="radio"], [role="checkbox"]'

interface AdvisorChatProps {
  message: string
  /** Changes when the step changes, which moves focus to the new heading. */
  focusKey: string
  /** A part of `message` set large, such as the figure the advisor names. */
  emphasis?: string
  /** Hides the message, and its live-region copy, from session replays. */
  masked?: boolean
  className?: string
}

export function AdvisorChat({ message, focusKey, emphasis, masked, className }: AdvisorChatProps) {
  const headingRef = useRef<HTMLHeadingElement>(null)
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

  return (
    <div className={cn(className, masked && 'ph-no-capture')}>
      <p ref={liveRef} className="sr-only" aria-live="polite" />
      <div className="flex items-center gap-2">
        <img
          src="/images/advisor.webp"
          alt={m.onboarding_advisor_name()}
          width={36}
          height={36}
          className="size-9 shrink-0 rounded-full"
        />
        <p className="text-small text-muted-foreground font-medium">
          {m.onboarding_advisor_writes({ name: m.onboarding_advisor_name() })}
        </p>
      </div>
      {/* No layout animation: the bubble resizes in the same frame the step remounts, so they move as one. */}
      <h2
        ref={headingRef}
        tabIndex={-1}
        className="bg-card text-body text-foreground mt-2 rounded-2xl rounded-tl-sm p-4 text-pretty outline-none"
      >
        <motion.span
          key={message}
          data-advisor-message
          className="block"
          initial={{ opacity: 0 }}
          animate={{ opacity: 1, transition: softExit }}
        >
          <Emphasised message={message} emphasis={emphasis} />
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
      <strong className="font-heading text-h5 text-foreground font-bold leading-none tabular-nums">
        {emphasis}
      </strong>
      {message.slice(at + emphasis.length)}
    </>
  )
}
