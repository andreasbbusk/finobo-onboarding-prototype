/** Walks `ONBOARDING_STEPS` in the app's own order; a step without a filler in `FILLERS` fails `pnpm typecheck`. */
import type { Page } from '@playwright/test'

import { ONBOARDING_STEPS, type OnboardingRoutePath } from '~/features/onboarding/lib/steps'

import type { HomeName } from '../fakes/homes/index.ts'
import type { Customer } from '../fixtures/customer.ts'
import { expect, type Sms } from '../fixtures/test.ts'
import { FILLERS } from './fillers.ts'

/** Everything a filler may read. A field joins when a test needs a different answer. */
export interface JourneyContext {
  page: Page
  customer: Customer
  sms: Sms
  /** Which Raadtilbolig home the customer's address search finds. */
  home: HomeName
}

export type StepFiller = (context: JourneyContext) => Promise<void>

export type StepFillers = Record<OnboardingRoutePath, StepFiller>

/** From `/onboarding`, filling each step in turn. Ends on the last step's page, or on `stopAt`'s page with it unfilled. */
export async function walkOnboarding(
  context: JourneyContext,
  stopAt?: OnboardingRoutePath,
): Promise<void> {
  await context.page.goto('/onboarding')
  await walkOnboardingFrom(context, ONBOARDING_STEPS[0].to, stopAt)
}

/** Like `walkOnboarding`, but from `from`'s page, which is already open, filling it first. */
export async function walkOnboardingFrom(
  context: JourneyContext,
  from: OnboardingRoutePath,
  stopAt?: OnboardingRoutePath,
): Promise<void> {
  const start = ONBOARDING_STEPS.findIndex((step) => step.to === from)
  for (const step of ONBOARDING_STEPS.slice(start)) {
    await expect(context.page, `the flow should reach ${step.to}`).toHaveURL(step.to)
    if (step.to === stopAt) return
    await FILLERS[step.to](context)
  }
}
