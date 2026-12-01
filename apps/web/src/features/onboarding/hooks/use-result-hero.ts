import { useQuery } from '@tanstack/react-query'

import { toCalculatorRequest } from '../lib/calculation'
import { resolveResultHero, toOnboardingResult } from '../lib/result'
import { savingsQuery } from '../onboarding.queries'
import { useOnboardingStore } from '../onboarding.store'

/** The hero the result page opens with, which the economic check's advisor also names. Null without a figure to base it on. */
export function useResultHero() {
  const home = useOnboardingStore((state) => state.home)
  const loans = useOnboardingStore((state) => state.loans)
  const contact = useOnboardingStore((state) => state.contact)
  const purpose = useOnboardingStore((state) => state.purpose)
  const household = useOnboardingStore((state) => state.household)
  const income = useOnboardingStore((state) => state.income)
  const bank = useOnboardingStore((state) => state.bank)
  const fixedExpenses = useOnboardingStore((state) => state.fixedExpenses)
  const request = toCalculatorRequest({
    home,
    loans,
    contact,
    purpose,
    household,
    income,
    bank,
    fixedExpenses,
  })
  const savings = useQuery(savingsQuery(request))
  const result = request && savings.data ? toOnboardingResult(request, savings.data) : null
  const hero = result ? resolveResultHero(purpose.options, result) : null
  return { hero, result, request, savings }
}
