import type { EstimateFixedExpensesRequest } from '@finobo/api-contracts/generated/client'
import {
  calculateRefinancingRequestFixedMonthlyExpensesMax,
  calculateRefinancingRequestFixedMonthlyExpensesMin,
} from '@finobo/api-contracts/generated/zod'
import { z } from 'zod'

import type { Household } from './household'
import { incomeRequest, type Income } from './income'

/** The calculation's limits; the 500 kr step is the stepper's own, from v4. */
export const EXPENSES_RANGE = {
  min: calculateRefinancingRequestFixedMonthlyExpensesMin,
  max: calculateRefinancingRequestFixedMonthlyExpensesMax,
  step: 500,
} as const

/** Fixed monthly expenses in kroner: the estimate the user accepted, or their own figure. */
export const fixedExpensesSchema = z
  .number()
  .int()
  .min(EXPENSES_RANGE.min)
  .max(EXPENSES_RANGE.max)
  .nullable()

/** The household the estimate is for, with the salaries once any is known. */
export function estimateRequest(
  household: Household,
  income: Income,
): EstimateFixedExpensesRequest {
  return {
    household: { adults: household.adults, children: household.children },
    income: incomeRequest(income, household),
  }
}
