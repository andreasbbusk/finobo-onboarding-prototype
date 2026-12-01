import { describe, expect, it } from 'vitest'

import type { OnboardingResult } from '../../../../lib/result'
import { economicCheckAdvisor } from '../economic-check-advisor'

const savings = (level: OnboardingResult['savings']['level']): OnboardingResult['savings'] => ({
  amount: 18_000,
  monthly: 1_500,
  level,
})

describe('economicCheckAdvisor', () => {
  it.each(['low', 'high', 'veryHigh'] as const)('names the yearly savings at level %s', (level) => {
    expect(economicCheckAdvisor({ firstName: 'Anne', savings: savings(level) })).toEqual({
      message: 'onboarding_advisor_economic_check',
      emphasis: 'onboarding_advisor_economic_check_savings',
    })
  })

  it.each([
    ['savings under 5.000 kr', savings('none')],
    ['a failed or skipped calculation', undefined],
  ])('falls back to the figureless loss line for %s', (_, input) => {
    expect(economicCheckAdvisor({ firstName: 'Anne', savings: input })).toEqual({
      message: 'onboarding_advisor_economic_check_low',
    })
  })
})
