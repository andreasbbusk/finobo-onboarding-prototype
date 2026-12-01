import { redirect } from '@tanstack/react-router'

import * as m from '~/paraglide/messages.js'

import { type OnboardingData, useOnboardingStore } from '../onboarding.store'
import { isPhoneVerified } from './contact'
import { isDebtStepComplete } from './loans'
import { isPropertyComplete } from './property'

interface OnboardingStep {
  to: string
  title: () => string
  isComplete: (state: OnboardingData) => boolean
  /** False for a page after the counted ones, which shows the progress as complete. */
  counted?: boolean
  /** A second page of the counted step before it: it shows that step's progress and is never counted itself. */
  continues?: boolean
  /** Once complete, the steps at or before it close and send the user on to the next one. */
  locksPrevious?: boolean
  /** A page in columns: no sticky header or stepper, and from lg up the footer's width. */
  wide?: boolean
}

/**
 * The flow's order. Moving an entry moves the step everywhere: the index redirect,
 * progress, back, continue and the guard. Its counted steps are the progress total, so pages
 * behind the flow stay out of this list.
 */
export const ONBOARDING_STEPS = [
  {
    to: '/onboarding/address',
    title: m.onboarding_progress_title_home,
    isComplete: (state) => isPropertyComplete(state.home?.property ?? null),
  },
  {
    to: '/onboarding/purpose',
    title: m.onboarding_progress_title_purpose,
    isComplete: () => true,
  },
  {
    to: '/onboarding/debt',
    title: m.onboarding_progress_title_debt,
    isComplete: (state) => isDebtStepComplete(state.loans),
  },
  {
    to: '/onboarding/bank',
    title: m.onboarding_progress_title_bank,
    // Skippable: the list can fail with a 503, and some customers won't name their bank.
    isComplete: () => true,
  },
  {
    to: '/onboarding/household',
    title: m.onboarding_progress_title_household,
    isComplete: () => true,
  },
  {
    to: '/onboarding/income',
    title: m.onboarding_progress_title_economy,
    // Skippable, as in Paper's "13 Økonomi", so a customer who won't share their salary still gets through.
    isComplete: () => true,
  },
  {
    to: '/onboarding/expenses',
    title: m.onboarding_progress_title_economy,
    isComplete: (state) => state.fixedExpenses !== null,
    // Paper's "15 Økonomi — udgifter" counts as the same step as the income page.
    continues: true,
  },
  {
    to: '/onboarding/contact',
    title: m.onboarding_progress_title_contact,
    // An answered check means the number was proved, so a lost proof never reopens contact: the booking card asks for a new code.
    isComplete: (state) =>
      state.economicCheck !== null || isPhoneVerified(state.contact, state.phoneProof),
    // Verifying the number ties it to the lead, and the calculation follows, so the answers before it can no longer change.
    locksPrevious: true,
  },
  {
    to: '/onboarding/economic-check',
    title: m.onboarding_progress_title_economic_check,
    isComplete: (state) => state.economicCheck !== null,
    locksPrevious: true,
    counted: false,
  },
  {
    to: '/onboarding/result',
    title: m.onboarding_progress_title_result,
    isComplete: () => true,
    counted: false,
    wide: true,
  },
] as const satisfies readonly OnboardingStep[]

export type OnboardingRoutePath = (typeof ONBOARDING_STEPS)[number]['to']

const STEPS: readonly OnboardingStep[] = ONBOARDING_STEPS
const COUNTED_STEPS = STEPS.filter((step) => step.counted !== false && !step.continues)

function stepIndex(pathname: string) {
  const trimmed = pathname.length > 1 && pathname.endsWith('/') ? pathname.slice(0, -1) : pathname
  return ONBOARDING_STEPS.findIndex((step) => step.to === trimmed)
}

export function resolveOnboardingStep(pathname: string) {
  const index = stepIndex(pathname)
  const step = ONBOARDING_STEPS[index]
  if (!step) return undefined
  const total = COUNTED_STEPS.length
  const shown = STEPS[index]?.continues
    ? COUNTED_STEPS.findLast((counted) => STEPS.indexOf(counted) < index)
    : STEPS[index]
  const position = shown ? COUNTED_STEPS.indexOf(shown) : -1
  return {
    step,
    wide: STEPS[index]?.wide === true,
    previous: STEPS[index - 1]?.locksPrevious ? undefined : ONBOARDING_STEPS[index - 1],
    next: ONBOARDING_STEPS[index + 1],
    progress: { current: position < 0 ? total + 1 : position + 1, total },
  }
}

export type ResolvedOnboardingStep = NonNullable<ReturnType<typeof resolveOnboardingStep>>

// Every redirect here keeps the query. GTM loads after them and reads `utm_*`, `gclid` and `np-ref`
// from the URL, so a landing redirect that drops the query loses the campaign (PLAT-960).
const KEEP_QUERY = { search: true, replace: true } as const

/** The `/onboarding` index: start at the first step, with the landing query still in the URL. */
export function redirectToFirstStep(): never {
  throw redirect({ to: ONBOARDING_STEPS[0].to, ...KEEP_QUERY })
}

/** Runs on every navigation, so back, refresh and a deep link all meet the same lock and gaps. */
export function requireStepPrerequisites(pathname: string) {
  const index = stepIndex(pathname)
  if (index < 0) return
  const state = useOnboardingStore.getState()
  // A lock holds only while everything before it is complete, or it and the missing-step redirect bounce forever.
  const lock = STEPS.findLastIndex(
    (step, at) =>
      at >= index &&
      step.locksPrevious &&
      step.isComplete(state) &&
      STEPS.slice(0, at).every((earlier) => earlier.isComplete(state)),
  )
  const afterLock = ONBOARDING_STEPS[lock + 1]
  if (lock >= 0 && afterLock) throw redirect({ to: afterLock.to, ...KEEP_QUERY })
  const missing = ONBOARDING_STEPS.slice(0, index).find((step) => !step.isComplete(state))
  if (missing) throw redirect({ to: missing.to, ...KEEP_QUERY })
}
