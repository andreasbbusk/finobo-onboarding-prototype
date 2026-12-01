import type { OnboardingData } from '../onboarding.store'
import { isIncomeComplete } from './income'
import type { OnboardingRoutePath } from './steps'

type StepOutcome = 'completed' | 'skipped' | 'confirmed' | 'verified' | 'view' | 'selected' | 'sent'

export type StepCompleted = {
  step: string
  step_number: number
  // v4's `4c_result` has none.
  step_outcome?: StepOutcome
  step_category: string
  step_group: string
  step_screen?: string
  // Bank step only: whether the land registry suggested a bank, and where the stored one came from.
  bank_suggested?: boolean
  bank_source?: 'suggestion' | 'own'
}

function stepEvent(
  step: string,
  step_number: number,
  step_outcome: StepOutcome,
  step_category: string,
  step_group: string,
): StepCompleted {
  return { step, step_number, step_outcome, step_category, step_group }
}

function situationStep(
  prefix: string,
  group: string,
  outcome: StepOutcome,
  screen?: string,
): StepCompleted {
  return {
    ...stepEvent(
      screen ? `${prefix}_${screen}_${outcome}` : `${prefix}_${outcome}`,
      2,
      outcome,
      'situation',
      group,
    ),
    ...(screen && { step_screen: screen }),
  }
}

function bankStep(state: OnboardingData): StepCompleted {
  const suggested = state.home?.suggestedBank?.name ?? null
  return {
    ...situationStep('2bank', 'bank', state.bank === null ? 'skipped' : 'completed'),
    bank_suggested: suggested !== null,
    ...(state.bank !== null && { bank_source: state.bank === suggested ? 'suggestion' : 'own' }),
  }
}

// The economy screens also send the group's own id, which funnels on the whole economy step count.
function economyStep(outcome: StepOutcome, screen: string) {
  return [
    situationStep('2eco', 'economy', outcome, screen),
    situationStep('2eco', 'economy', outcome),
  ]
}

/**
 * The `calculator_step_completed` payloads for leaving a step, in the step ids the other calculator
 * flow sends, so PostHog funnels compare both during the traffic split. None for the economic check,
 * which gets events of its own, or the result, the last page.
 */
export function stepCompletedPayloads(
  to: OnboardingRoutePath,
  state: OnboardingData,
): readonly StepCompleted[] {
  // Long but flat: one arm per step, and a step with no arm fails the build.
  switch (to) {
    case '/onboarding/address':
      return [stepEvent('1b_property_confirmed', 1, 'confirmed', 'address', 'property')]
    case '/onboarding/purpose':
      return [situationStep('2purpose', 'purpose', 'completed')]
    case '/onboarding/debt':
      return [stepEvent('2debt_completed', 2, 'completed', 'debt', 'debt')]
    case '/onboarding/household':
      return [situationStep('2hh', 'household', 'completed')]
    // Continue needs a bank and a complete income, so leaving without one was the skip link.
    case '/onboarding/bank':
      return [bankStep(state)]
    case '/onboarding/income':
      return economyStep(
        isIncomeComplete(state.income, state.household) ? 'completed' : 'skipped',
        'income',
      )
    case '/onboarding/expenses':
      return economyStep('completed', 'expenses')
    case '/onboarding/contact':
      return [stepEvent('3c_otp_verified', 3, 'verified', 'otp', 'otp_verify')]
    case '/onboarding/economic-check':
    case '/onboarding/result':
      return []
  }
}

// The moments v4 sends besides entering and leaving a step, with v4's payloads.

export const LANDING_VIEWED = stepEvent('0_landing_view', 0, 'view', 'landing', 'landing')
export const ADDRESS_SELECTED = stepEvent(
  '1a_address_selected',
  1,
  'selected',
  'address',
  'address',
)
export const CONTACT_COMPLETED = stepEvent(
  '3a_contact_completed',
  3,
  'completed',
  'contact',
  'contact',
)
export const OTP_SENT = stepEvent('3b_otp_sent', 3, 'sent', 'otp', 'otp_send')

/**
 * The `calculator_step_completed` payload for showing a step, as v4 sends it. None for the address
 * step, where v4 has only its landing view, or the economic check, which gets events of its own.
 */
export function stepViewedPayload(to: OnboardingRoutePath): StepCompleted | undefined {
  switch (to) {
    case '/onboarding/address':
    case '/onboarding/economic-check':
      return undefined
    case '/onboarding/purpose':
      return situationStep('2purpose', 'purpose', 'view')
    case '/onboarding/debt':
      return stepEvent('2debt_view', 2, 'view', 'debt', 'debt')
    case '/onboarding/bank':
      return situationStep('2bank', 'bank', 'view')
    case '/onboarding/household':
      return situationStep('2hh', 'household', 'view')
    // v4 names the screen in the id but sends no `step_screen` with a view.
    case '/onboarding/income':
      return stepEvent('2eco_income_view', 2, 'view', 'situation', 'economy')
    case '/onboarding/expenses':
      return stepEvent('2eco_expenses_view', 2, 'view', 'situation', 'economy')
    case '/onboarding/contact':
      return stepEvent('3a_contact_view', 3, 'view', 'contact', 'contact')
    // v4 sends it once the check is answered, which is when the result opens.
    case '/onboarding/result':
      return { step: '4c_result', step_number: 4, step_category: 'result', step_group: 'result' }
  }
}
