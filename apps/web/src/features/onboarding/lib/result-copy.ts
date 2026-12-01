import * as m from '~/paraglide/messages.js'

import type { HeroMetric, HeroPurpose } from './result'

type Trail = 'equity' | 'month' | 'year'

const trailOf = (metric: HeroMetric): Trail => (metric.kind === 'equity' ? 'equity' : metric.per)

/** The words after the hero's figure, per Paper's test cases for each purpose. */
const HERO_TRAIL: Record<HeroPurpose, Record<Trail, () => string>> = {
  renovation: {
    equity: m.onboarding_result_trail_renovation,
    month: m.onboarding_result_trail_renovation_month,
    year: m.onboarding_result_trail_renovation_year,
  },
  investing: {
    equity: m.onboarding_result_trail_investing,
    month: m.onboarding_result_trail_investing_month,
    year: m.onboarding_result_trail_investing_year,
  },
  room: {
    equity: m.onboarding_result_trail_room,
    month: m.onboarding_result_savings_per_month,
    year: m.onboarding_result_savings_per_year,
  },
  purchase: {
    equity: m.onboarding_result_trail_purchase,
    month: m.onboarding_result_trail_purchase_month,
    year: m.onboarding_result_trail_purchase_year,
  },
  overview: {
    equity: m.onboarding_result_trail_overview,
    month: m.onboarding_result_savings_per_month,
    year: m.onboarding_result_savings_per_year,
  },
}

// Only the secondaries a purpose can show have their own words; the rest never occur.
const SECONDARY_TRAIL: Record<HeroPurpose, Partial<Record<Trail, () => string>>> = {
  renovation: {
    month: m.onboarding_result_secondary_renovation_month,
    year: m.onboarding_result_secondary_renovation_year,
  },
  investing: {
    equity: m.onboarding_result_secondary_investing,
    year: m.onboarding_result_secondary_investing_year,
  },
  room: { equity: m.onboarding_result_secondary_room },
  purchase: {
    equity: m.onboarding_result_secondary_purchase,
    year: m.onboarding_result_secondary_purchase_year,
  },
  overview: { equity: m.onboarding_result_secondary_overview },
}

/** The result page and the economic check's advisor share these words, so both name the figure the same way. */
export const heroLead = (metric: HeroMetric) =>
  metric.kind === 'equity'
    ? m.onboarding_result_hero_equity_lead()
    : m.onboarding_result_hero_savings_lead()

export const heroTrail = (purpose: HeroPurpose, metric: HeroMetric) =>
  HERO_TRAIL[purpose][trailOf(metric)]()

export const secondaryTrail = (purpose: HeroPurpose, metric: HeroMetric) =>
  (SECONDARY_TRAIL[purpose][trailOf(metric)] ?? HERO_TRAIL[purpose][trailOf(metric)])()

// Whole kroner, rounded: a register estimate can carry øre. A non-breaking space keeps "kr." on the amount's line.
export const kroner = (amount: number, locale: string) =>
  `${new Intl.NumberFormat(locale, { maximumFractionDigits: 0 }).format(amount)}\u00A0kr.`

const MILLION = 1_000_000

export const debtInMillions = (amount: number, locale: string) =>
  m.onboarding_result_millions({
    amount: new Intl.NumberFormat(locale, {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    }).format(amount / MILLION),
  })
