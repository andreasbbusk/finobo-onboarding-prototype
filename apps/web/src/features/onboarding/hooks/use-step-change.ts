import { softExit } from '@finobo/ui'
import { useCanGoBack, useNavigate, useRouter } from '@tanstack/react-router'
import { animate } from 'motion/react'
import { type RefObject, useEffect, useMemo, useRef, useState } from 'react'

import { useOnboardingStore } from '../onboarding.store'
import { fadeBack, fadeOut, prefersReducedMotion } from '../lib/fade'
import { popBack } from '../lib/pop-back'
import {
  ONBOARDING_STEPS,
  type OnboardingRoutePath,
  resolveOnboardingStep,
  type ResolvedOnboardingStep,
} from '../lib/steps'
import { trackStepLeft } from '../lib/tracking'

/**
 * How the step being mounted enters: from below after continue, from above after back. Null after
 * the browser's own back or forward, where an iPhone's edge swipe has already slid the page.
 */
export type StepEntry = 'forward' | 'back' | null

/** The way back or continue is taking the user, kept until the step it leads to has shown. */
export interface PendingEntry {
  to: string
  direction: 'forward' | 'back'
  arrived: boolean
}

/**
 * Keeps the entry while the step it was set on is still showing and while its step mounts, and
 * drops it once any other step shows after that, so the browser's own back or forward finds none.
 */
export function settleEntry(entry: PendingEntry | null, showing: string): PendingEntry | null {
  if (!entry) return null
  if (showing === entry.to) return entry.arrived ? entry : { ...entry, arrived: true }
  return entry.arrived ? null : entry
}

/** Back and continue for the current step, run behind a fade so the route swap and scroll happen off screen. */
export function useStepChange(
  { step, next, previous, wide }: ResolvedOnboardingStep,
  stepArea: RefObject<HTMLDivElement | null>,
) {
  const navigate = useNavigate()
  const router = useRouter()
  const canGoBack = useCanGoBack()
  const changing = useRef(false)
  // The first step rises in like one continued to.
  const [entry, setEntry] = useState<PendingEntry | null>({
    to: step.to,
    direction: 'forward',
    arrived: false,
  })
  const settled = settleEntry(entry, step.to)
  if (settled !== entry) setEntry(settled)

  // The code alone: a preload runs the guard, which redirects while this step is still open.
  // Every later step, nearest first and one at a time: a step with nothing to fill in is left before 3G brings the next one's code.
  useEffect(() => {
    void (async () => {
      for (const later of ONBOARDING_STEPS.slice(ONBOARDING_STEPS.indexOf(step) + 1))
        await router.loadRouteChunk(router.routesByPath[later.to])
    })()
  }, [step, router])

  const changes = useMemo(() => {
    async function changeStep(
      to: OnboardingRoutePath,
      direction: 'forward' | 'back',
      change: () => Promise<unknown>,
    ) {
      const area = stepArea.current
      if (!area || changing.current) return
      changing.current = true
      const from = router.state.location.pathname
      const reducedMotion = prefersReducedMotion()
      // The advisor's words and portrait, and between a wide page and a stepped one the header or
      // logo, leave with the step instead of cutting over.
      const advisor = document.querySelector('[data-advisor-message]')
      const portrait = document.querySelector('[data-advisor-portrait]')
      const header =
        resolveOnboardingStep(to)?.wide === wide
          ? null
          : document.querySelector('[data-step-header]')
      // The debt list sits in the aside, outside the step area, so it leaves on its own.
      const loanList = document.querySelector('[data-loan-list]')
      // The page footer rides on the step's height, so its top edge at the screen's foot would jump with the swap.
      const pageFooter = document.querySelector('footer')
      // The footer's second action belongs to this step; the primary stays and glides to the next step's place.
      const secondary = document.querySelector('[data-step-secondary]')
      const leaving = [advisor, portrait, header, loanList, pageFooter, secondary].filter(
        (element) => element !== null,
      )
      try {
        // A slow connection may still be fetching the step's code: the old step stays until it is in, not an empty page.
        await router.loadRouteChunk(router.routesByPath[to])
        const y = reducedMotion ? 0 : direction === 'forward' ? -4 : 4
        // Not awaited: the tap that continues can also change the advisor's message, which removes
        // its element mid-fade, and an animation on a removed element never finishes.
        void fadeOut(leaving)
        await animate(area, { opacity: 0, y }, softExit)
        setEntry({ to, direction, arrived: false })
        await change()
      } finally {
        changing.current = false
        // The step area only remounts on a new step, so a change that failed or redirected back must bring it back.
        if (router.state.location.pathname === from) {
          setEntry(null)
          void animate(area, { opacity: 1, y: 0 }, softExit)
        }
        // A message the next step repeats keeps its element, so it fades back here; a new one fades itself in.
        fadeBack(leaving)
      }
    }

    return {
      goNext: next
        ? () =>
            void changeStep(next.to, 'forward', async () => {
              // Before navigating: the next step's view fires as it mounts, and funnels need the leave first.
              trackStepLeft(step.to, useOnboardingStore.getState())
              await navigate({ to: next.to })
            })
        : undefined,
      goBack: previous
        ? () =>
            void changeStep(previous.to, 'back', () =>
              popBack(router, canGoBack, () => navigate({ to: previous.to, replace: true })),
            )
        : undefined,
    }
  }, [step, next, previous, wide, canGoBack, navigate, router, stepArea])

  return { ...changes, entry: settled?.to === step.to ? settled.direction : null }
}
