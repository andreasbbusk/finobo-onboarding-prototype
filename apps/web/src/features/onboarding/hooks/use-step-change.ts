import { softExit } from '@finobo/ui'
import { useCanGoBack, useNavigate, useRouter } from '@tanstack/react-router'
import { animate } from 'motion/react'
import { type RefObject, useEffect, useMemo, useRef } from 'react'

import { useOnboardingStore } from '../onboarding.store'
import { popBack } from '../lib/pop-back'
import {
  ONBOARDING_STEPS,
  type OnboardingRoutePath,
  type ResolvedOnboardingStep,
} from '../lib/steps'
import { trackStepLeft } from '../lib/tracking'

/** Back and continue for the current step, run behind a fade so the route swap and scroll happen off screen. */
export function useStepChange(
  { step, next, previous }: ResolvedOnboardingStep,
  stepArea: RefObject<HTMLDivElement | null>,
) {
  const navigate = useNavigate()
  const router = useRouter()
  const canGoBack = useCanGoBack()
  const changing = useRef(false)

  // The code alone: a preload runs the guard, which redirects while this step is still open.
  // Every later step, nearest first and one at a time: a step with nothing to fill in is left before 3G brings the next one's code.
  useEffect(() => {
    void (async () => {
      for (const later of ONBOARDING_STEPS.slice(ONBOARDING_STEPS.indexOf(step) + 1))
        await router.loadRouteChunk(router.routesByPath[later.to])
    })()
  }, [step, router])

  return useMemo(() => {
    async function changeStep(to: OnboardingRoutePath, change: () => Promise<unknown>) {
      const area = stepArea.current
      if (!area || changing.current) return
      changing.current = true
      const from = router.state.location.pathname
      const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches
      try {
        // A slow connection may still be fetching the step's code: the old step stays until it is in, not an empty page.
        await router.loadRouteChunk(router.routesByPath[to])
        await animate(area, { opacity: 0, y: reducedMotion ? 0 : -4 }, softExit)
        await change()
      } finally {
        changing.current = false
        // The step area only remounts on a new step, so a change that failed or redirected back must bring it back.
        if (router.state.location.pathname === from)
          void animate(area, { opacity: 1, y: 0 }, softExit)
      }
    }

    return {
      goNext: next
        ? () =>
            void changeStep(next.to, async () => {
              // Before navigating: the next step's view fires as it mounts, and funnels need the leave first.
              trackStepLeft(step.to, useOnboardingStore.getState())
              await navigate({ to: next.to })
            })
        : undefined,
      goBack: previous
        ? () =>
            void changeStep(previous.to, () =>
              popBack(router, canGoBack, () => navigate({ to: previous.to, replace: true })),
            )
        : undefined,
    }
  }, [step, next, previous, canGoBack, navigate, router, stepArea])
}
