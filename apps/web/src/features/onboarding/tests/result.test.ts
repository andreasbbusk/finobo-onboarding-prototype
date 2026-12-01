import { describe, expect, it } from 'vitest'

import type {
  CalculateRefinancingResponse,
  CalculateRefinancingRequest,
} from '@finobo/api-contracts/generated/client'

import { type OnboardingResult, resolveResultHero, toOnboardingResult } from '../lib/result'

const metrics = (
  equity: OnboardingResult['equity']['level'],
  savings: OnboardingResult['savings']['level'],
) => ({
  equity: { amount: 850_000, level: equity },
  savings: { amount: 30_000, monthly: 2_500, level: savings },
})

const kinds = (hero: ReturnType<typeof resolveResultHero>) =>
  hero.kind === 'figure' ? [hero.primary.kind, hero.secondary?.kind ?? null] : hero.kind

describe('resolveResultHero', () => {
  it('leads with equity for renovation, in the renovation words', () => {
    const hero = resolveResultHero(['renovation'], metrics('high', 'high'))
    expect(hero).toEqual({
      kind: 'figure',
      purpose: 'renovation',
      primary: { kind: 'equity', amount: 850_000 },
      secondary: { kind: 'savings', amount: 30_000, per: 'year' },
    })
  })

  it('shows no figure for a move alone, but lets a higher-priority purpose win', () => {
    expect(resolveResultHero(['move'], metrics('high', 'high'))).toEqual({ kind: 'move' })
    expect(kinds(resolveResultHero(['move', 'overview'], metrics('high', 'high')))).toEqual([
      'savings',
      'equity',
    ])
  })

  it('lets the highest-priority purpose decide', () => {
    expect(kinds(resolveResultHero(['room', 'renovation'], metrics('low', 'high')))).toEqual([
      'equity',
      'savings',
    ])
  })

  it.each([[[]], [['overview'] as const]])('leads with savings for overview (%j)', (options) => {
    expect(kinds(resolveResultHero(options, metrics('high', 'high')))).toEqual([
      'savings',
      'equity',
    ])
  })

  it('shows a very high saving per month', () => {
    const hero = resolveResultHero(['room'], metrics('none', 'veryHigh'))
    expect(hero).toEqual({
      kind: 'figure',
      purpose: 'room',
      primary: { kind: 'savings', amount: 2_500, per: 'month' },
      secondary: null,
    })
  })

  it.each([
    ['high', 'low', ['equity', 'savings']],
    ['low', 'high', ['savings', 'equity']],
    ['high', 'veryHigh', ['savings', 'equity']],
    ['low', 'low', ['equity', 'savings']],
    ['none', 'low', ['savings', null]],
  ] as const)('combo: equity %s and savings %s', (equity, savings, expected) => {
    expect(kinds(resolveResultHero(['purchase'], metrics(equity, savings)))).toEqual(expected)
  })

  it('swaps in the secondary when the primary has no level', () => {
    expect(kinds(resolveResultHero(['renovation'], metrics('none', 'low')))).toEqual([
      'savings',
      null,
    ])
  })

  it('shows no figure when neither metric has a level', () => {
    expect(resolveResultHero(['renovation', 'room'], metrics('none', 'none'))).toEqual({
      kind: 'withYou',
    })
  })
})

describe('toOnboardingResult', () => {
  const request = (propertyValue: number, debts: number[]) =>
    ({
      propertyValue,
      valueSource: 'avm',
      loans: debts.map((remainingDebt) => ({ remainingDebt })),
    }) as CalculateRefinancingRequest
  const calculation = (patch: Partial<CalculateRefinancingResponse>) =>
    ({
      monthlySavings: 1_400,
      yearlySavings: 17_000,
      debtReduction: 30_000,
      freeEquity: 850_000,
      currentMonthlyPayment: 9_600,
      newMonthlyPayment: 8_200,
      loanToValue: 0.49,
      currentLoanCount: 2,
      newLoanCount: 1,
      ...patch,
    }) as CalculateRefinancingResponse

  it('reads the figures from the calculation and the debt from the request', () => {
    expect(toOnboardingResult(request(3_000_000, [1_200_000, 300_000]), calculation({}))).toEqual({
      equity: { amount: 850_000, level: 'high' },
      loanToValue: 0.49,
      savings: { amount: 17_000, monthly: 1_400, level: 'high' },
      today: { monthlyPayment: 9_600, totalDebt: 1_500_000, loanCount: 2 },
      proposed: { monthlyPayment: 8_200, totalDebt: 1_470_000, loanCount: 1 },
    })
  })

  it.each([
    [0.5999, 'high'],
    [0.6, 'low'],
    [0.7999, 'low'],
    [0.8, 'none'],
  ] as const)('levels equity on loan-to-value: %d is %s', (loanToValue, level) => {
    const result = toOnboardingResult(request(3_000_000, [1_000_000]), calculation({ loanToValue }))
    expect(result.equity.level).toBe(level)
  })

  it('has no equity level without free equity', () => {
    const result = toOnboardingResult(request(3_000_000, [100_000]), calculation({ freeEquity: 0 }))
    expect(result.equity.level).toBe('none')
  })

  it.each([
    [25_000, 'veryHigh'],
    [24_000, 'high'],
    [11_000, 'high'],
    [10_000, 'low'],
    [5_000, 'low'],
    [4_000, 'none'],
    [0, 'none'],
    [-2_000, 'none'],
  ] as const)('levels a yearly saving of %i kr. as %s', (yearlySavings, level) => {
    const result = toOnboardingResult(
      request(3_000_000, [1_000_000]),
      calculation({ yearlySavings }),
    )
    expect(result.savings.level).toBe(level)
  })
})
