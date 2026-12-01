import { describe, expect, it } from 'vitest'

import { toCalculatorRequest } from '../lib/calculation'
import { BLANK_CONTACT } from '../lib/contact'
import { BLANK_LOAN, type Loan } from '../lib/loans'
import type { PurposeOption } from '../lib/purpose-options'
import { completeMortgage as mortgage, completeProperty, savedHome } from './saved-home'

const carLoan: Loan = {
  ...BLANK_LOAN,
  id: '9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d',
  kind: 'other',
  otherCategory: 'car',
  remainingDebt: 90_000,
  interestRate: 5.9,
  monthlyPayment: 1_800,
}

const fromAvm = {
  ...savedHome,
  lookupResult: { ...completeProperty, estimatedValueSignal: 'avm' as const },
}

const household = { adults: 2, children: 1 }
const noPurpose = { options: [], note: '' }
const contact = { ...BLANK_CONTACT, email: ' anna@example.dk ' }
const answers = {
  home: fromAvm,
  loans: [mortgage],
  contact,
  purpose: noPurpose,
  household,
  income: { adult1: 45_000, adult2: 32_000 },
  bank: 'Nordea',
  fixedExpenses: 18_500,
}

describe('toCalculatorRequest', () => {
  it('sends the looked-up value with its source, every loan, and who it is for', () => {
    expect(toCalculatorRequest({ ...answers, loans: [mortgage, carLoan] })).toEqual({
      propertyValue: 2_450_000,
      valueSource: 'avm',
      loans: [
        {
          id: mortgage.id,
          category: 'realkredit',
          rateType: 'fast',
          repayment: 'afdrag',
          remainingDebt: 1_200_000,
          interestRate: 4,
          remainingTermYears: 25,
        },
        {
          id: carLoan.id,
          category: 'car',
          remainingDebt: 90_000,
          interestRate: 5.9,
          monthlyPayment: 1_800,
        },
      ],
      email: 'anna@example.dk',
      consents: [
        { consentType: 'customer_service_communication', granted: true },
        { consentType: 'marketing_information', granted: true },
      ],
      property: completeProperty,
      household,
      income: { firstAdultGrossMonthlySalary: 45_000, secondAdultGrossMonthlySalary: 32_000 },
      bank: 'Nordea',
      fixedMonthlyExpenses: 18_500,
      goals: [],
    })
  })

  it('sends a skipped bank and unknown expenses as null', () => {
    expect(toCalculatorRequest({ ...answers, bank: null, fixedExpenses: null })).toMatchObject({
      bank: null,
      fixedMonthlyExpenses: null,
    })
  })

  it('sends only the first salary for one adult, even with a second left behind', () => {
    expect(
      toCalculatorRequest({ ...answers, household: { adults: 1, children: 0 } })?.income,
    ).toEqual({ firstAdultGrossMonthlySalary: 45_000 })
  })

  it('sends no income until both adults have a salary', () => {
    for (const income of [
      { adult1: null, adult2: null },
      { adult1: 45_000, adult2: null },
    ]) {
      expect(toCalculatorRequest({ ...answers, income })?.income).toBeNull()
    }
  })

  it('marks a value the user changed as their own', () => {
    const corrected = {
      ...fromAvm,
      property: { ...completeProperty, estimatedValue: 2_600_000 },
    }
    expect(toCalculatorRequest({ ...answers, home: corrected })).toMatchObject({
      propertyValue: 2_600_000,
      valueSource: 'user_input',
    })
  })

  it('has no request without a home', () => {
    expect(toCalculatorRequest({ ...answers, home: null })).toBeNull()
  })

  it('has no request while an other loan lacks its payment', () => {
    const unpaid = { ...carLoan, monthlyPayment: null }
    expect(toCalculatorRequest({ ...answers, loans: [mortgage, unpaid] })).toBeNull()
  })

  it('has no request without a valid email', () => {
    expect(toCalculatorRequest({ ...answers, contact: BLANK_CONTACT })).toBeNull()
  })

  describe('goals', () => {
    const goalsFor = (purpose: { options: PurposeOption[]; note: string }) =>
      toCalculatorRequest({ ...answers, purpose })?.goals

    it('sends the chosen options in order', () => {
      expect(goalsFor({ options: ['renovation', 'move'], note: '' })).toEqual([
        { kind: 'renovation' },
        { kind: 'move' },
      ])
    })

    it('sends the trimmed note last, as an other goal', () => {
      expect(goalsFor({ options: ['purchase'], note: '  A new roof  ' })).toEqual([
        { kind: 'purchase' },
        { kind: 'other', freeText: 'A new roof' },
      ])
    })

    it('adds nothing for a blank note', () => {
      expect(goalsFor({ options: [], note: '   ' })).toEqual([])
    })
  })
})
