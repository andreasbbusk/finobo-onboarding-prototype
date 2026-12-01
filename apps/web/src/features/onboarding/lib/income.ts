import type { HouseholdIncomeInput } from '@finobo/api-contracts/generated/client'
import {
  householdIncomeInputFirstAdultGrossMonthlySalaryMax,
  householdIncomeInputFirstAdultGrossMonthlySalaryMin,
} from '@finobo/api-contracts/generated/zod'
import { z } from 'zod'

import type { Household } from './household'

/** The API's limits on a salary; both adults share them. */
export const INCOME_RANGE = {
  min: householdIncomeInputFirstAdultGrossMonthlySalaryMin,
  max: householdIncomeInputFirstAdultGrossMonthlySalaryMax,
} as const

const grossMonthlySalary = z.number().int().min(INCOME_RANGE.min).max(INCOME_RANGE.max).nullable()

/** Gross monthly salary per adult, null until it is entered. */
export const incomeSchema = z.object({ adult1: grossMonthlySalary, adult2: grossMonthlySalary })

export type Income = z.infer<typeof incomeSchema>

export const BLANK_INCOME: Income = { adult1: null, adult2: null }

/** The second adult's salary counts only while the household has two adults. */
export function isIncomeComplete(income: Income, household: Household) {
  return incomeRequest(income, household) !== null
}

/** The salaries as the API takes them. Null until every adult's salary is entered, so one salary never stands for two. */
export function incomeRequest(income: Income, household: Household): HouseholdIncomeInput | null {
  const { adult1, adult2 } = income
  if (adult1 === null) return null
  if (household.adults < 2) return { firstAdultGrossMonthlySalary: adult1 }
  if (adult2 === null) return null
  return { firstAdultGrossMonthlySalary: adult1, secondAdultGrossMonthlySalary: adult2 }
}
