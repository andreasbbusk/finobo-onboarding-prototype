import { describe, expect, it } from 'vitest'

import { BLANK_LOAN, type Loan, withKind } from '../../../../lib/loans'
import { debtAdvisor } from '../debt-advisor'

let next = 0
const id = () => `123e4567-e89b-42d3-a456-${String(++next).padStart(12, '0')}`
const blank = (): Loan => ({ ...BLANK_LOAN, id: id() })
const mortgage = (patch: Partial<Loan> = {}): Loan => ({
  ...blank(),
  kind: 'realkredit',
  rateType: 'fast',
  repayment: 'afdrag',
  remainingDebt: 1_000_000,
  interestRate: 4,
  remainingTermYears: 20,
  ...patch,
})
const carLoan = (): Loan => ({
  ...blank(),
  kind: 'other',
  otherCategory: 'car',
  remainingDebt: 100_000,
  interestRate: 6,
  monthlyPayment: 2_000,
})
const registered = (): Loan => ({
  ...mortgage({ remainingTermYears: null }),
  registerEntry: {
    kind: 'realkredit',
    rateType: 'fast',
    remainingDebt: 1_000_000,
    interestRate: 4,
    remainingTermYears: null,
    variableSubtype: null,
    refinancingDate: '2030-01-01',
  },
})
const key = (loans: Loan[], open: Loan | null) => debtAdvisor(loans, open)[1]

describe('debtAdvisor with a loan open', () => {
  it('asks for the home loan first when nothing is saved', () => {
    const open = blank()
    expect(key([], open)).toBe('debt-start')
  })

  it('asks for the next loan once one is saved', () => {
    const open = blank()
    expect(key([mortgage(), open], open)).toBe('debt-next')
  })

  it('still asks for the home loan when only another kind is saved', () => {
    const open = blank()
    expect(key([carLoan(), open], open)).toBe('debt-next-home')
  })

  it('says to save once every figure is in', () => {
    const open = mortgage()
    expect(key([open], open)).toBe('debt-ready')
  })

  it('asks to check what the register found', () => {
    const open = registered()
    expect(key([open], open)).toBe('debt-registered')
  })

  it('does not talk about the register while another new loan is open', () => {
    const open = blank()
    expect(key([registered(), open], open)).toBe('debt-start')
  })

  it('says where the register differs once the kind is changed', () => {
    const open = withKind(registered(), 'banklaan')
    expect(key([open], open)).toBe('debt-off-register')
  })
})

describe('debtAdvisor with the list showing', () => {
  it('starts over when every loan is gone', () => {
    expect(key([], null)).toBe('debt-start')
  })

  it('points at the loan that is missing something', () => {
    expect(key([mortgage(), blank()], null)).toBe('debt-open')
  })

  it('asks for a home loan when only other loans are saved', () => {
    expect(key([carLoan()], null)).toBe('debt-home')
  })

  it('invites more loans once a home loan is saved', () => {
    expect(key([mortgage()], null)).toBe('debt-saved')
  })

  it('says the list is full at the limit', () => {
    const loans = [mortgage(), ...Array.from({ length: 20 }, carLoan)]
    expect(key(loans, null)).toBe('debt-full')
  })
})

describe('debtAdvisor beside the list', () => {
  const beside = (loans: Loan[], open: Loan | null) => debtAdvisor(loans, open, true)[1]
  const half = (): Loan => ({ ...carLoan(), monthlyPayment: null })

  it('keeps one message for the first loan while it is typed', () => {
    const blankOpen = blank()
    const typed = { ...blank(), kind: 'realkredit' as const, remainingDebt: 500_000 }
    expect(beside([], blankOpen)).toBe('debt-start')
    expect(beside([typed], typed)).toBe('debt-start')
  })

  it('asks for the next loan on a blank card, and for the home loan when there is none', () => {
    const open = blank()
    expect(beside([mortgage()], open)).toBe('debt-next-beside')
    expect(beside([carLoan()], open)).toBe('debt-next-home')
  })

  it('names the loan that is open and unfinished once there are several', () => {
    const open = half()
    expect(beside([mortgage(), open], open)).toBe('debt-filling-2')
    expect(beside([open, mortgage()], open)).toBe('debt-filling-1')
  })

  it('says what is left once the open loan is complete, since nothing is left to save', () => {
    const open = mortgage()
    expect(beside([open], open)).toBe('debt-ready-more')
    expect(beside([open, half()], open)).toBe('debt-ready-next-2')
    const car = carLoan()
    expect(beside([car], car)).toBe('debt-ready-home')
  })

  it('still talks about the register for a registered loan', () => {
    const open = registered()
    expect(beside([open], open)).toBe('debt-registered')
    const off = withKind(registered(), 'banklaan')
    expect(beside([off], off)).toBe('debt-off-register')
  })
})
