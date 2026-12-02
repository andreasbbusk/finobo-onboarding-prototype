import type { RegisteredLoan } from '@finobo/api-contracts/generated/client'
import { MAX_LOANS_PER_CATEGORY } from '@finobo/api-contracts/generated/loan-limits'
import { LoanInput } from '@finobo/api-contracts/generated/zod'
import { describe, expect, it } from 'vitest'

import {
  BLANK_LOAN,
  debtTotal,
  decimalsOf,
  isDebtStepComplete,
  isCategoryFull,
  isKindFull,
  isEstimated,
  isLoanComplete,
  isRegisterGap,
  type Loan,
  loanSchema,
  toLoanInputs,
  missingFields,
  replaceRegisteredLoans,
  isEmptyLoan,
  isOffRegister,
  isUnconfirmedRegistered,
  withKind,
} from '../lib/loans'

const blank: Loan = { ...BLANK_LOAN, id: '123e4567-e89b-42d3-a456-426614174000' }

const mortgage: Loan = {
  ...blank,
  kind: 'realkredit',
  rateType: 'fast',
  repayment: 'afdrag',
  remainingDebt: 648_000,
  interestRate: 1.5,
  remainingTermYears: 26,
}

const carLoan: Loan = {
  ...blank,
  kind: 'other',
  otherCategory: 'car',
  remainingDebt: 145_000,
  monthlyPayment: 3_200,
  interestRate: 5.9,
}

const times = (count: number, loan: Loan) => Array.from({ length: count }, () => loan)

describe('missingFields', () => {
  it.each([
    ['none for a complete mortgage', mortgage, []],
    [
      'the empty required fields in display order',
      { ...mortgage, rateType: null, remainingTermYears: null },
      ['rateType', 'remainingTermYears'],
    ],
    [
      'every empty field of an other loan',
      { ...carLoan, otherCategory: null, monthlyPayment: null, interestRate: null },
      ['otherCategory', 'monthlyPayment', 'interestRate'],
    ],
    ['none before a kind is picked', blank, []],
  ])('%s', (_, loan, missing) => {
    expect(missingFields(loan)).toEqual(missing)
  })
})

describe('isLoanComplete', () => {
  it.each([
    ['a mortgage with every field', mortgage, true],
    ['a mortgage without its term', { ...mortgage, remainingTermYears: null }, false],
    ['an other loan, which has no term', carLoan, true],
    ['an other loan without its payment', { ...carLoan, monthlyPayment: null }, false],
    ['an other loan without its rate', { ...carLoan, interestRate: null }, false],
    ['an other loan without its debt', { ...carLoan, remainingDebt: null }, false],
    ['an other loan without its category', { ...carLoan, otherCategory: null }, false],
    ['a loan with no kind', blank, false],
  ])('%s: %s', (_, loan, complete) => {
    expect(isLoanComplete(loan)).toBe(complete)
  })

  it.each(['realkredit', 'banklaan', 'car', 'consumer', 'student', 'family'] as const)(
    'maps a complete %s loan to an input the contract accepts',
    (category) => {
      const loan: Loan =
        category === 'realkredit' || category === 'banklaan'
          ? { ...mortgage, kind: category }
          : { ...carLoan, otherCategory: category }
      expect(LoanInput.safeParse(toLoanInputs([loan])[0]).success).toBe(true)
    },
  )

  it('sends an other loan with its payment and nothing the contract refuses', () => {
    expect(toLoanInputs([carLoan])[0]).toEqual({
      id: carLoan.id,
      category: 'car',
      remainingDebt: 145_000,
      interestRate: 5.9,
      monthlyPayment: 3_200,
    })
  })

  it('does not default an empty payment to 0', () => {
    const input = toLoanInputs([{ ...carLoan, monthlyPayment: null }])[0]
    expect(LoanInput.safeParse(input).success).toBe(false)
  })

  it('keeps an other loan without its category, so the request is refused rather than short a loan', () => {
    const inputs = toLoanInputs([mortgage, { ...carLoan, otherCategory: null }])
    expect(inputs).toHaveLength(2)
    expect(LoanInput.safeParse(inputs[1]).success).toBe(false)
  })

  it('takes its ranges from the contract', () => {
    expect(loanSchema.safeParse({ ...mortgage, interestRate: 101 }).success).toBe(false)
  })
})

describe('loan limits', () => {
  it('does not count the loan under edit against its own category', () => {
    const loans = times(MAX_LOANS_PER_CATEGORY.realkredit, mortgage)
    expect(isCategoryFull('realkredit', loans)).toBe(true)
    expect(isCategoryFull('realkredit', loans, 0)).toBe(false)
  })

  it.each<[Parameters<typeof isCategoryFull>[0], Loan]>([
    ['realkredit', mortgage],
    ['banklaan', { ...mortgage, kind: 'banklaan' as const }],
    ['car', carLoan],
    ['student', { ...carLoan, otherCategory: 'student' as const }],
  ])('fills %s at the contract limit', (category, loan) => {
    const limit = MAX_LOANS_PER_CATEGORY[category]
    expect(isCategoryFull(category, times(limit - 1, loan))).toBe(false)
    expect(isCategoryFull(category, times(limit, loan))).toBe(true)
  })

  it('closes the other-loans tile only once every other category is full', () => {
    const others = (['car', 'consumer', 'student', 'family'] as const).flatMap((otherCategory) =>
      times(MAX_LOANS_PER_CATEGORY[otherCategory], { ...carLoan, otherCategory }),
    )
    expect(isKindFull('other', others.slice(1))).toBe(false)
    expect(isKindFull('other', others)).toBe(true)
    expect(isKindFull('realkredit', others)).toBe(false)
  })
})

describe('isDebtStepComplete', () => {
  it('needs every stored loan complete, and at least one home loan', () => {
    expect(isDebtStepComplete([])).toBe(false)
    expect(isDebtStepComplete([blank])).toBe(false)
    expect(isDebtStepComplete([mortgage, { ...carLoan, remainingDebt: null }])).toBe(false)
    expect(isDebtStepComplete([mortgage, carLoan])).toBe(true)
  })

  it('is not met by other loans alone', () => {
    expect(isDebtStepComplete([carLoan])).toBe(false)
  })
})

describe('debtTotal', () => {
  it('counts and sums the loans that have a remaining debt', () => {
    const started = { ...blank, kind: 'banklaan' as const }
    expect(debtTotal([mortgage, started, carLoan])).toEqual({ count: 2, sum: 793_000 })
  })
})

describe('replaceRegisteredLoans', () => {
  const registeredLoan = (patch: Partial<RegisteredLoan> = {}): RegisteredLoan => ({
    category: 'realkredit',
    remainingDebt: 900_000,
    interestRate: 3.5,
    remainingTermYears: 20,
    rateType: 'fast',
    refinancingDate: null,
    lender: null,
    ...patch,
  })
  const prefilled = (patch: Partial<RegisteredLoan> = {}) =>
    replaceRegisteredLoans([], [registeredLoan(patch)])[0] ?? blank
  const kindsOf = (loans: readonly Loan[]) => loans.map((loan) => loan.kind)

  it('copies the values, marks them estimated and leaves repayment to the user', () => {
    const loan = prefilled()
    expect(loan).toMatchObject({
      kind: 'realkredit',
      rateType: 'fast',
      repayment: null,
      remainingDebt: 900_000,
      interestRate: 3.5,
      remainingTermYears: 20,
    })
    expect(isEstimated(loan, 'remainingDebt')).toBe(true)
    expect(isEstimated(loan, 'interestRate')).toBe(true)
    expect(isEstimated(loan, 'remainingTermYears')).toBe(true)
    expect(isLoanComplete(loan)).toBe(false)
  })

  it('sends the F-variant and refinancing date on, the F-variant only while variable', () => {
    const loan = prefilled({
      rateType: 'variabel',
      variableSubtype: 'F_KORT',
      refinancingDate: '2027-01-01',
    })
    expect(toLoanInputs([loan])[0]).toMatchObject({
      variableSubtype: 'F_KORT',
      refinancingDate: '2027-01-01',
    })
    expect(toLoanInputs([{ ...loan, rateType: 'fast' }])[0]).toEqual(
      expect.not.objectContaining({ variableSubtype: expect.anything() }),
    )
  })

  it('leaves the F-variant and refinancing date off a bank loan', () => {
    const loan = prefilled({
      category: 'banklaan',
      rateType: 'variabel',
      variableSubtype: 'F_KORT',
      refinancingDate: '2027-01-01',
    })
    const input = toLoanInputs([loan])[0]
    expect(input).not.toHaveProperty('variableSubtype')
    expect(input).not.toHaveProperty('refinancingDate')
  })

  it('leaves a term of 0 empty and not estimated', () => {
    const loan = prefilled({ remainingTermYears: 0 })
    expect(loan.remainingTermYears).toBeNull()
    expect(isEstimated(loan, 'remainingTermYears')).toBe(false)
    expect(missingFields(loan)).toContain('remainingTermYears')
  })

  it('flags a gap only on a field the register fills', () => {
    const loan = prefilled({ remainingTermYears: 0 })
    expect(isRegisterGap(loan, 'remainingTermYears')).toBe(true)
    expect(isRegisterGap(loan, 'repayment')).toBe(false)
  })

  it('stores a loan that parses on restore', () => {
    const loan = prefilled({ remainingTermYears: 0 })
    expect(loanSchema.safeParse(loan).success).toBe(true)
  })

  it('stops being estimated when the value is edited, and again when typed back', () => {
    const loan = prefilled()
    expect(isEstimated({ ...loan, interestRate: 4 }, 'interestRate')).toBe(false)
    expect(isEstimated({ ...loan, interestRate: 3.5 }, 'interestRate')).toBe(true)
    expect(isEstimated({ ...loan, interestRate: null }, 'interestRate')).toBe(false)
  })

  it('keeps typed loans and replaces the loans of an earlier address', () => {
    const old = prefilled({ remainingDebt: 111_000 })
    const loans = replaceRegisteredLoans(
      [mortgage, old],
      [registeredLoan({ remainingDebt: 222_000 })],
    )
    expect(loans).toHaveLength(2)
    expect(loans[0]).toBe(mortgage)
    expect(loans[1]?.remainingDebt).toBe(222_000)
  })

  it('respects the category limit, counting the loans kept', () => {
    const banklaan = registeredLoan({ category: 'banklaan' })
    const limit = MAX_LOANS_PER_CATEGORY.realkredit
    const loans = replaceRegisteredLoans(times(limit - 1, mortgage), [
      registeredLoan(),
      registeredLoan(),
      banklaan,
    ])
    expect(kindsOf(loans)).toEqual([...Array<string>(limit).fill('realkredit'), 'banklaan'])
  })
})

describe('withKind', () => {
  const registeredMortgage = replaceRegisteredLoans(
    [],
    [
      {
        category: 'realkredit',
        remainingDebt: 900_000,
        interestRate: 3.5,
        remainingTermYears: 20,
        rateType: 'variabel',
        variableSubtype: 'F_KORT',
        refinancingDate: '2027-01-01',
        lender: null,
      },
    ],
  )[0] as Loan

  it('leaves the register values on the registered kind when the loan becomes another one', () => {
    const loan = withKind(registeredMortgage, 'banklaan')
    expect(loan).toMatchObject({
      kind: 'banklaan',
      rateType: null,
      remainingDebt: null,
      interestRate: null,
      remainingTermYears: null,
    })
    const input = toLoanInputs([{ ...loan, rateType: 'variabel' }])[0]
    expect(input).not.toHaveProperty('variableSubtype')
    expect(input).not.toHaveProperty('refinancingDate')
  })

  it('carries what the user typed on the registered loan', () => {
    const loan = withKind(
      { ...registeredMortgage, interestRate: 4, repayment: 'afdrag' },
      'banklaan',
    )
    expect(loan).toMatchObject({ interestRate: 4, repayment: 'afdrag', remainingDebt: null })
    expect(isEstimated({ ...loan, remainingDebt: 900_000 }, 'remainingDebt')).toBe(false)
  })

  it('brings the register values back on the registered kind, under what was typed since', () => {
    const away = withKind(registeredMortgage, 'banklaan')
    const back = withKind({ ...away, interestRate: 4 }, 'realkredit')
    expect(back).toMatchObject({ rateType: 'variabel', remainingDebt: 900_000, interestRate: 4 })
    expect(isEstimated(back, 'remainingDebt')).toBe(true)
    expect(isEstimated(back, 'interestRate')).toBe(false)
    expect(toLoanInputs([back])[0]).toMatchObject({ refinancingDate: '2027-01-01' })
  })

  it('carries a typed loan to the other home kind with every figure', () => {
    expect(withKind(mortgage, 'banklaan')).toMatchObject({ ...mortgage, kind: 'banklaan' })
  })

  it('carries debt and rate to another loan and back, and keeps the rest for the way back', () => {
    const other = withKind(mortgage, 'other')
    expect(other).toMatchObject({ remainingDebt: 648_000, interestRate: 1.5, monthlyPayment: null })
    expect(missingFields(other)).toEqual(['otherCategory', 'monthlyPayment'])
    expect(withKind(other, 'realkredit')).toMatchObject({ ...mortgage, kind: 'realkredit' })
  })

  it("sends only the open kind's fields", () => {
    const input = toLoanInputs([
      { ...withKind(mortgage, 'other'), otherCategory: 'car', monthlyPayment: 2_000 },
    ])[0]
    expect(input).toEqual({
      id: mortgage.id,
      category: 'car',
      remainingDebt: 648_000,
      interestRate: 1.5,
      monthlyPayment: 2_000,
    })
  })

  it('asks to confirm a registered loan only on its registered kind', () => {
    expect(isUnconfirmedRegistered(registeredMortgage)).toBe(true)
    expect(isUnconfirmedRegistered(withKind(registeredMortgage, 'banklaan'))).toBe(false)
  })

  it('tells a registered loan put under another kind apart', () => {
    expect(isOffRegister(registeredMortgage)).toBe(false)
    expect(isOffRegister(withKind(registeredMortgage, 'banklaan'))).toBe(true)
    expect(isOffRegister(withKind(mortgage, 'banklaan'))).toBe(false)
  })

  it('calls a loan empty only when it has a kind and nothing typed, and no register entry', () => {
    expect(isEmptyLoan({ ...blank, kind: 'banklaan' })).toBe(true)
    expect(isEmptyLoan({ ...blank, kind: 'banklaan', remainingDebt: 100_000 })).toBe(false)
    expect(isEmptyLoan(registeredMortgage)).toBe(false)
  })

  it('stays a loan the store can restore after a switch', () => {
    expect(loanSchema.safeParse(withKind(registeredMortgage, 'other')).success).toBe(true)
  })
})

describe('decimalsOf', () => {
  it.each([
    [0.0001, 4],
    [0.01, 2],
    [1, 0],
  ])('reads %s as %s decimals', (multipleOf, decimals) => {
    expect(decimalsOf(multipleOf)).toBe(decimals)
  })
})

describe('a four-decimal interest rate', () => {
  it('is a home loan input the contract accepts, unchanged', () => {
    const input = toLoanInputs([{ ...mortgage, interestRate: 4.3751 }])[0]
    expect(input?.interestRate).toBe(4.3751)
    expect(LoanInput.safeParse(input).success).toBe(true)
  })
})
