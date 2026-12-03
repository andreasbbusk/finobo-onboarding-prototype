import { riseIn, settle, softExit, swapInPlace } from '@finobo/ui'
import { animate, AnimatePresence, motion, type Variants } from 'motion/react'
import { type ReactNode, type RefObject, useLayoutEffect, useMemo, useRef, useState } from 'react'

import { BrandLogo } from '~/components/BrandLogo'
import { useIsDesktop } from '~/hooks/use-is-desktop'

import { prefersReducedMotion } from '../../lib/fade'
import type { ResolvedOnboardingStep } from '../../lib/steps'
import { stepViewTracking } from '../../lib/tracking'
import { AdvisorChat } from './AdvisorChat'
import { OnboardingFooter } from './OnboardingFooter'
import { type OnboardingAdvisor, OnboardingShellContext } from './onboarding-shell-context'
import { OnboardingStepper } from './OnboardingStepper'
import { type StepEntry, useStepChange } from '../../hooks/use-step-change'

// riseIn, from above when back brought the step, so the page moves the way the user went.
const stepEnter: Variants = {
  ...riseIn,
  hidden: (entry: StepEntry) => ({ opacity: 0, y: entry === 'back' ? -8 : 8 }),
}

interface OnboardingShellProps {
  resolved: ResolvedOnboardingStep
  children: ReactNode
}

export function OnboardingShell({ resolved, children }: OnboardingShellProps) {
  const [actionsSlot, setActionsSlot] = useState<HTMLDivElement | null>(null)
  const [backSlot, setBackSlot] = useState<HTMLDivElement | null>(null)
  const [advisor, setAdvisor] = useState<(OnboardingAdvisor & { step: string }) | null>(null)
  const stepArea = useRef<HTMLDivElement>(null)
  const { goNext, goBack, entry } = useStepChange(resolved, stepArea)
  const [trackStepViewed] = useState(stepViewTracking)

  // Stable within a step, so a new advisor message re-renders the shell without re-rendering the step.
  const step = resolved.step.to
  // Layout, not passive: a step's own effects run before the shell's, and its events (the result's
  // calendar view) must follow the step's view in ordered funnels. The route is ssr: false.
  useLayoutEffect(() => trackStepViewed(step), [step, trackStepViewed])
  const shell = useMemo(
    () => ({
      showAdvisor: (next: OnboardingAdvisor) => setAdvisor({ ...next, step }),
      goNext,
      goBack,
      actionsSlot,
      backSlot,
    }),
    [step, goNext, goBack, actionsSlot, backSlot],
  )

  // The header leaves before a wide page and the wide logo before a stepped one, so the arriving
  // chrome fades in. Only after such a switch: a first load shows it at once.
  const [layout, setLayout] = useState({ wide: resolved.wide, switched: false })
  if (layout.wide !== resolved.wide) setLayout({ wide: resolved.wide, switched: true })
  const chromeEnter = layout.switched ? 'page-enter' : ''

  // An 880px column plus its padding. Matches the footer's edges, with room under the logo and above the footer in proportion to the 80px between sections.
  const wide = resolved.wide ? 'lg:max-w-236 lg:px-8' : ''
  // The split layout belongs to the current step's advisor message.
  const split = advisor?.step === step && advisor.split === true
  const debtStep = step === '/onboarding/debt'
  const desktop = useIsDesktop()
  const glideAddress =
    desktop && step === '/onboarding/address' && advisor?.step === step && !prefersReducedMotion()
  // The advisor text reflows when the layout flips, so it dips in opacity as it changes.
  const aside = useRef<HTMLDivElement>(null)
  const asideFade = useRef<HTMLDivElement>(null)
  const stepColumn = useRef<HTMLDivElement>(null)
  useColumnGlide(aside, glideAddress, split)
  useColumnGlide(stepColumn, glideAddress, split)
  const wasSplit = useRef(split)
  useLayoutEffect(() => {
    if (wasSplit.current === split) return
    wasSplit.current = split
    // Not the column itself: that element is gliding, and a second animate() would replace it.
    if (!debtStep && asideFade.current && !prefersReducedMotion())
      void animate(asideFade.current, { opacity: [0.4, 1] }, softExit)
  }, [debtStep, split])
  const stepBounds = resolved.wide
    ? 'lg:[--step-width:59rem] lg:[--step-gutter:2rem]'
    : split
      ? 'lg:[--step-width:74rem] lg:[--step-gutter:2rem]'
      : 'lg:[--step-width:40rem] lg:[--step-gutter:0px]'
  const columns = resolved.wide
    ? 'lg:pb-24'
    : split
      ? 'lg:grid lg:content-start lg:grid-cols-[minmax(0,19fr)_minmax(0,25fr)] lg:gap-x-12 lg:pt-16 lg:pb-0'
      : 'lg:gap-8 lg:pt-16 lg:pb-0'
  const asideLayout = resolved.wide ? 'contents' : 'max-lg:contents lg:flex lg:flex-col'
  const advisorBlock = useAdvisorGlide(step, advisor?.step === step, split)

  return (
    <div className={`bg-background flex min-h-dvh flex-col ${stepBounds}`}>
      {/* 95% below lg, so the footer's top edge shows there is more below. svh, not dvh: dvh tracks
          the mobile toolbar as it collapses, so the footer would move during a scroll. From lg, with
          actions, the column fills the screen so the site footer stays below the fold. A tall form
          still pushes the buttons down; it does not add a second gap under the card. */}
      <div className="flex min-h-[95svh] flex-1 flex-col lg:has-[[data-step-actions]:not(:empty)]:min-h-svh">
        {resolved.wide ? (
          <div
            data-step-header
            className={`${chromeEnter} mx-auto w-full max-w-2xl px-4 pb-3 pt-5 sm:px-6 sm:pb-4 sm:pt-8 lg:pb-14 ${wide}`}
          >
            <BrandLogo variant="lockup" className="h-7 w-auto shrink-0" />
          </div>
        ) : (
          <header
            data-step-header
            className="scroll-lift sticky-header-offset bg-background/85 sticky top-0 z-10 backdrop-blur-md lg:static lg:bg-transparent lg:backdrop-blur-none"
          >
            {/* The fade sits on the content, not the header, whose own animation is the scroll lift. */}
            <div
              className={`${chromeEnter} mx-auto flex w-full max-w-2xl flex-col gap-3 px-4 pb-3 pt-5 sm:px-6 sm:pb-4 sm:pt-8 lg:max-w-none lg:px-20 lg:pb-0 lg:grid lg:grid-cols-[1fr_40rem_1fr] lg:items-center`}
            >
              <div className="flex items-end justify-between gap-4 lg:contents">
                {/* From lg a step with a back shows it here, in the logo's place. */}
                <div className="group/back shrink-0 lg:col-start-1">
                  <div ref={setBackSlot} data-step-back className="max-lg:hidden empty:hidden" />
                  <BrandLogo
                    variant="lockup"
                    className="h-7 w-auto lg:group-has-[[data-step-back]:not(:empty)]/back:hidden"
                  />
                </div>
                {/* A plain cross-fade: the header stays put on every step, so it should not move.
                    relative: popLayout pins the leaving title in place while the next one fades in. */}
                {/* From lg the title sits above the progress bar in the column; this one stays for screen readers. */}
                <h1 className="font-heading text-h4 text-foreground relative min-w-0 flex-1 text-balance text-right font-bold tracking-tight lg:sr-only">
                  <AnimatePresence mode="popLayout" initial={false}>
                    <motion.span
                      key={step}
                      className="block"
                      initial="hidden"
                      animate="visible"
                      exit="exit"
                      variants={swapInPlace}
                    >
                      {resolved.step.title()}
                    </motion.span>
                  </AnimatePresence>
                </h1>
              </div>
              <OnboardingStepper progress={resolved.progress} className="lg:hidden" />
              {/* From lg the progress sits in the header beside the logo, fixed in place whatever the step's layout does. */}
              <OnboardingStepper
                progress={resolved.progress}
                title={resolved.step.title()}
                className="max-lg:hidden lg:col-start-2"
              />
            </div>
          </header>
        )}

        <div
          data-layout={split ? 'split' : 'column'}
          className={`mx-auto flex w-full max-w-2xl flex-1 flex-col gap-6 px-4 pb-16 pt-2 sm:gap-7 sm:px-6 lg:max-w-(--step-width) lg:px-(--step-gutter) ${columns}`}
        >
          {/* Below lg this wrapper dissolves, so the advisor stacks over the step as it always did. */}
          <div ref={aside} data-aside className={`${asideLayout} lg:gap-10`}>
            <div ref={asideFade} className="max-lg:contents">
              <div ref={advisorBlock} className={`${asideLayout} lg:gap-6`}>
                {/* Mounts with the step's first message, so the first key never counts as a step change.
                    Hidden, not unmounted, on a step with no message of its own: a remount would forget the
                    last key, and the next step's heading would never take focus. */}
                {advisor && (
                  <AdvisorChat
                    message={advisor.message}
                    focusKey={advisor.focusKey}
                    emphasis={advisor.emphasis}
                    masked={advisor.masked}
                    longSubline={advisor.longSubline}
                    className={advisor.step !== step ? 'hidden' : undefined}
                  />
                )}
              </div>
            </div>
          </div>
          <div ref={stepColumn} className="flex min-h-0 flex-1 flex-col">
            <motion.div
              key={resolved.step.to}
              ref={stepArea}
              data-step-area
              className="flex min-h-0 flex-1 flex-col"
              custom={entry}
              initial={entry ? 'hidden' : false}
              animate="visible"
              variants={stepEnter}
            >
              <OnboardingShellContext value={shell}>{children}</OnboardingShellContext>
            </motion.div>
          </div>
        </div>
        <div
          ref={setActionsSlot}
          data-step-actions
          className="bg-background hidden shrink-0 empty:hidden lg:block"
        />
      </div>
      <OnboardingFooter wide={resolved.wide} />
    </div>
  )
}

/**
 * Carries Anne over from the step before: a step that moves her (into or out of the split) glides
 * her block from her old place, like the footer's button, while the new message fades in. She stays
 * on screen through the change, so without it she jumped while everything around her faded.
 * Page coordinates, so the scroll reset between steps does not count as movement.
 */
function useAdvisorGlide(step: string, ready: boolean, split: boolean) {
  const ref = useRef<HTMLDivElement>(null)
  const last = useRef<{ x: number; y: number } | null>(null)
  const from = useRef<{ x: number; y: number } | null>(null)
  const shownStep = useRef(step)

  useLayoutEffect(() => {
    const element = ref.current
    // display: contents below lg has no box, and nothing there moves.
    if (!element || getComputedStyle(element).display === 'contents') return
    if (shownStep.current !== step) {
      shownStep.current = step
      from.current = last.current
    }
    const here = placeOf(element)
    last.current = here
    // The step's own message sets the layout (split or not), so the glide waits for it.
    const start = from.current
    if (!ready || !start) return
    from.current = null
    if (prefersReducedMotion() || (start.x === here.x && start.y === here.y)) return
    void animate(element, { x: [start.x - here.x, 0], y: [start.y - here.y, 0] }, settle)
  }, [step, ready, split])

  return ref
}

/**
 * Glides the address columns when the split changes while that step is already showing.
 * Arriving from another step snaps into place: the step's own entrance is the only move then.
 */
function useColumnGlide(ref: RefObject<HTMLElement | null>, glide: boolean, split: boolean) {
  const last = useRef<{ x: number; y: number } | null>(null)
  const splitSeen = useRef(split)
  const wasGliding = useRef(false)
  const running = useRef<ReturnType<typeof animate> | null>(null)

  useLayoutEffect(() => {
    const element = ref.current
    if (!element || getComputedStyle(element).display === 'contents') return
    const drawn = new DOMMatrix(getComputedStyle(element).transform)
    const here = placeOf(element)
    const start = last.current
    const splitChanged = splitSeen.current !== split
    // The column was just placed by the step change. Gliding here replays the address split.
    const arrived = glide && !wasGliding.current
    last.current = here
    splitSeen.current = split
    wasGliding.current = glide
    if (!glide) {
      running.current?.stop()
      running.current = null
      element.style.transform = ''
      return
    }
    if (!start || !splitChanged || arrived) return
    const x = start.x - here.x + drawn.m41
    const y = start.y - here.y + drawn.m42
    if (x === 0 && y === 0) return
    running.current?.stop()
    running.current = animate(element, { x: [x, 0], y: [y, 0] }, settle)
  }, [glide, ref, split])
}

/** The element's place in the page, ignoring a glide transform already on it. */
function placeOf(element: HTMLElement) {
  const drawn = new DOMMatrix(getComputedStyle(element).transform)
  const box = element.getBoundingClientRect()
  return {
    x: box.left - drawn.m41 + window.scrollX,
    y: box.top - drawn.m42 + window.scrollY,
  }
}
