import { Button, settle, softExit } from '@finobo/ui'
import { animate, AnimatePresence, motion } from 'motion/react'
import { type ReactNode, type RefObject, useLayoutEffect, useRef } from 'react'
import { createPortal } from 'react-dom'

import { useIsDesktop } from '~/hooks/use-is-desktop'
import * as m from '~/paraglide/messages.js'

import { prefersReducedMotion } from '../../lib/fade'

import { BackLink } from './BackLink'
import { useOnboardingShell } from './onboarding-shell-context'

export function StepFooter({
  children,
  onBack,
  secondary,
}: {
  children: ReactNode
  /** Replaces the step's back, for a sub-view that steps back within its step. */
  onBack?: () => void
  /** Desktop only: a second action left of the primary. Below lg the step shows it in its own place. */
  secondary?: ReactNode
}) {
  const { goBack, actionsSlot, backSlot } = useOnboardingShell()
  const back = onBack ?? goBack
  const desktop = useIsDesktop()
  const primary = useRef<HTMLDivElement>(null)
  useHorizontalGlide(primary)

  if (desktop) {
    // Each button is half the 40rem column, so a lone primary sits centred under the progress bar
    // and glides right as a second action fades in beside it, and back when it leaves.
    // One fixed height, so an outline button's border never lifts the primary as it glides.
    const slot = 'flex w-[calc(50%-0.5rem)] [&>*]:h-12 [&>*]:w-full [&>*]:whitespace-normal'
    return (
      <>
        {back &&
          backSlot &&
          createPortal(<BackLink onClick={back} className="min-h-12" />, backSlot)}
        {actionsSlot &&
          createPortal(
            <div className="mx-auto flex w-full max-w-160 justify-center gap-4 pt-6 pb-8">
              {/* Each step mounts its own footer, so the secondary fades in as the step does, and the
                  primary glides over from where the step before left it. */}
              <AnimatePresence mode="popLayout">
                {secondary && (
                  <motion.div
                    key="secondary"
                    data-step-secondary
                    className={slot}
                    initial={{ opacity: 0 }}
                    animate={{ opacity: 1, transition: settle }}
                    exit={{ opacity: 0, transition: softExit }}
                  >
                    {secondary}
                  </motion.div>
                )}
                <motion.div key="primary" ref={primary} className={slot}>
                  {children}
                </motion.div>
              </AnimatePresence>
            </div>,
            actionsSlot,
          )}
      </>
    )
  }

  return (
    <div className="mt-auto flex items-stretch gap-2 sm:items-center sm:justify-between">
      {back && (
        <Button
          type="button"
          variant="outline"
          className="min-h-12 min-w-24 flex-1 basis-0 px-0 sm:flex-none sm:basis-auto sm:px-6"
          onClick={back}
        >
          {m.onboarding_back()}
        </Button>
      )}
      {/* The primary hugs its label and the back takes the rest, so a pending spinner can grow (docs/design/layout.md).
          min-w-0 lets a long label wrap instead of pushing the row off-screen.
          sm:ml-auto keeps it on the right on a step with no back. */}
      <div className="flex min-w-0 max-sm:only:grow sm:ml-auto [&>*]:min-h-12 [&>*]:min-w-0 [&>*]:whitespace-normal [&>*]:text-balance [&>*]:leading-tight">
        {children}
      </div>
    </div>
  )
}

// The primary's left edge in the bar, kept across steps: each step mounts a footer of its own.
let lastLeft: number | null = null

/**
 * Glides the primary sideways to its new place. A layout animation measures in page space, so
 * a scroll during the change (closing a loan scrolls up) moved this sticky button up and down
 * too; offsetLeft is the bar's own coordinate, so only the sideways move is animated.
 */
function useHorizontalGlide(ref: RefObject<HTMLDivElement | null>) {
  useLayoutEffect(() => {
    const element = ref.current
    if (!element) return
    const left = element.offsetLeft
    const from = lastLeft
    lastLeft = left
    if (from === null || from === left || prefersReducedMotion()) return
    // Starts from where the button is drawn, so a glide that is cut short turns without a jump.
    const drawn = new DOMMatrix(getComputedStyle(element).transform).m41
    void animate(element, { x: [from + drawn - left, 0] }, settle)
  })
}
