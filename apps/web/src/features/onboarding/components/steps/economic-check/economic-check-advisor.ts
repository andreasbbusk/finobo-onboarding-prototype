import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import type { OnboardingResult } from '../../../lib/result'

interface EconomicCheckAdvisorInput {
  firstName: string
  /** Undefined when the calculator failed or had no case to run. */
  savings: OnboardingResult['savings'] | undefined
}

/**
 * The loss-framed bubble of laaneberegner-v4-azure, word for word: it converted about 120% better
 * than gain framing. `emphasis` is the part of `message` the bubble sets bold: the yearly savings.
 */
export function economicCheckAdvisor({ firstName, savings }: EconomicCheckAdvisorInput) {
  // `none` is v4's low-savings line too: under 5.000 kr. a year the bubble names no figure.
  if (!savings || savings.level === 'none') {
    return { message: m.onboarding_advisor_economic_check_low({ firstName }) }
  }
  const emphasis = m.onboarding_advisor_economic_check_savings({
    amount: new Intl.NumberFormat(getLocale(), { maximumFractionDigits: 0 }).format(savings.amount),
  })
  return {
    message: m.onboarding_advisor_economic_check({ firstName, savings: emphasis }),
    emphasis,
  }
}
