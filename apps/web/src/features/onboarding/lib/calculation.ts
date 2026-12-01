import { CalculateRefinancingRequest, type GoalInput } from '@finobo/api-contracts/generated/zod'

import type { OnboardingData, PurposeDraft } from '../onboarding.store'
import { CONTACT_CONSENTS } from './contact'
import { incomeRequest } from './income'
import { toLoanInputs } from './loans'

type CalculatorAnswers = Pick<
  OnboardingData,
  'home' | 'loans' | 'contact' | 'purpose' | 'household' | 'income' | 'bank' | 'fixedExpenses'
>

/** The chosen options in order, then the note as an `other` goal when it says anything. */
function toGoals({ options, note }: PurposeDraft): GoalInput[] {
  const freeText = note.trim()
  return [
    ...options.map((kind) => ({ kind })),
    ...(freeText ? [{ kind: 'other' as const, freeText }] : []),
  ]
}

/**
 * The case as the calculator takes it, with who it is for, or null when the answers do not make a valid one.
 *
 * Waiting on backend: feat/PLAT-542 replaces the property's `estimatedValueSignal`, read below, with
 * `estimatedValueSource`. Regenerate the contract and revisit this then.
 */
export function toCalculatorRequest({
  home,
  loans,
  contact,
  purpose,
  household,
  income,
  bank,
  fixedExpenses,
}: CalculatorAnswers) {
  if (!home) return null
  const { property, lookupResult } = home
  // The provider names its source only when it gave an estimate, so any other value is the user's.
  const valueSource =
    property.estimatedValue === lookupResult.estimatedValue
      ? (lookupResult.estimatedValueSignal ?? 'user_input')
      : 'user_input'
  const parsed = CalculateRefinancingRequest.safeParse({
    propertyValue: property.estimatedValue,
    valueSource,
    loans: toLoanInputs(loans),
    email: contact.email.trim(),
    consents: CONTACT_CONSENTS,
    property,
    household,
    income: incomeRequest(income, household),
    bank,
    fixedMonthlyExpenses: fixedExpenses,
    goals: toGoals(purpose),
  })
  return parsed.success ? parsed.data : null
}
