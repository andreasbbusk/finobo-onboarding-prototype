import { describe, expect, it } from 'vitest'

import type { PurposeOption } from '../lib/purpose-options'
import { type OnboardingResult, resolveResultHero } from '../lib/result'
import { heroLead, heroTrail, kroner, secondaryTrail } from '../lib/result-copy'

type Level<K extends 'equity' | 'savings'> = OnboardingResult[K]['level']

/** Lead, trail and secondary trail as message keys, or the hero kind when it shows no figure. */
function heroCopy(purpose: PurposeOption, equity: Level<'equity'>, savings: Level<'savings'>) {
  const hero = resolveResultHero([purpose], {
    equity: { amount: 850_000, level: equity },
    savings: { amount: 16_800, monthly: 2_500, level: savings },
  })
  if (hero.kind !== 'figure') return hero.kind
  const strip = (key: string) => key.replace('onboarding_result_', '')
  return [
    strip(heroLead(hero.primary)),
    strip(heroTrail(hero.purpose, hero.primary)),
    hero.secondary ? strip(secondaryTrail(hero.purpose, hero.secondary)) : null,
  ]
}

const EQUITY = 'hero_equity_lead'
const SAVINGS = 'hero_savings_lead'

// One row per artboard on Paper's "Test" page. F is the equity level, B the savings level.
describe("the result hero's words for Paper's test cases", () => {
  it.each([
    [
      'Renovering 1',
      'renovation',
      'high',
      'veryHigh',
      [EQUITY, 'trail_renovation', 'secondary_renovation_month'],
    ],
    [
      'Renovering 2',
      'renovation',
      'high',
      'high',
      [EQUITY, 'trail_renovation', 'secondary_renovation_year'],
    ],
    ['Renovering 3', 'renovation', 'high', 'none', [EQUITY, 'trail_renovation', null]],
    ['Renovering 4', 'renovation', 'none', 'veryHigh', [SAVINGS, 'trail_renovation_month', null]],
    ['Renovering 5', 'renovation', 'none', 'high', [SAVINGS, 'trail_renovation_year', null]],
    ['Renovering 6', 'renovation', 'none', 'none', 'withYou'],
    [
      'Opsparing 1',
      'investing',
      'high',
      'veryHigh',
      [SAVINGS, 'trail_investing_month', 'secondary_investing'],
    ],
    [
      'Opsparing 2',
      'investing',
      'high',
      'high',
      [SAVINGS, 'trail_investing_year', 'secondary_investing'],
    ],
    [
      'Opsparing 3',
      'investing',
      'high',
      'low',
      [EQUITY, 'trail_investing', 'secondary_investing_year'],
    ],
    ['Opsparing 4', 'investing', 'high', 'none', [EQUITY, 'trail_investing', null]],
    ['Opsparing 5', 'investing', 'none', 'veryHigh', [SAVINGS, 'trail_investing_month', null]],
    ['Opsparing 6', 'investing', 'none', 'high', [SAVINGS, 'trail_investing_year', null]],
    ['Opsparing 7', 'investing', 'none', 'none', 'withYou'],
    ['Mere luft 1', 'room', 'high', 'veryHigh', [SAVINGS, 'savings_per_month', 'secondary_room']],
    ['Mere luft 2', 'room', 'high', 'high', [SAVINGS, 'savings_per_year', 'secondary_room']],
    ['Mere luft 3', 'room', 'none', 'veryHigh', [SAVINGS, 'savings_per_month', null]],
    ['Mere luft 4', 'room', 'none', 'high', [SAVINGS, 'savings_per_year', null]],
    ['Mere luft 5', 'room', 'high', 'none', [EQUITY, 'trail_room', null]],
    ['Mere luft 6', 'room', 'none', 'none', 'withYou'],
    [
      'Større køb 1',
      'purchase',
      'high',
      'veryHigh',
      [SAVINGS, 'trail_purchase_month', 'secondary_purchase'],
    ],
    [
      'Større køb 2',
      'purchase',
      'high',
      'high',
      [SAVINGS, 'trail_purchase_year', 'secondary_purchase'],
    ],
    [
      'Større køb 3',
      'purchase',
      'high',
      'low',
      [EQUITY, 'trail_purchase', 'secondary_purchase_year'],
    ],
    ['Større køb 4', 'purchase', 'high', 'none', [EQUITY, 'trail_purchase', null]],
    ['Større køb 5', 'purchase', 'none', 'veryHigh', [SAVINGS, 'trail_purchase_month', null]],
    ['Større køb 6', 'purchase', 'none', 'high', [SAVINGS, 'trail_purchase_year', null]],
    ['Større køb 7', 'purchase', 'none', 'none', 'withYou'],
    [
      'Overblik 1',
      'overview',
      'high',
      'veryHigh',
      [SAVINGS, 'savings_per_month', 'secondary_overview'],
    ],
    ['Overblik 2', 'overview', 'high', 'high', [SAVINGS, 'savings_per_year', 'secondary_overview']],
    ['Overblik 3', 'overview', 'none', 'veryHigh', [SAVINGS, 'savings_per_month', null]],
    ['Overblik 4', 'overview', 'none', 'high', [SAVINGS, 'savings_per_year', null]],
    ['Overblik 5', 'overview', 'high', 'none', [EQUITY, 'trail_overview', null]],
    ['Overblik 6', 'overview', 'none', 'none', 'withYou'],
    ['Flytte/købe bolig 1', 'move', 'high', 'veryHigh', 'move'],
  ] as const)('%s', (_, purpose, equity, savings, expected) => {
    expect(heroCopy(purpose, equity, savings)).toEqual(expected)
  })
})

describe('kroner', () => {
  it('shows whole kroner, rounded to the nearest krone', () => {
    expect(kroner(815_836.381, 'da')).toBe('815.836\u00A0kr.')
    expect(kroner(815_836.5, 'da')).toBe('815.837\u00A0kr.')
  })
})
