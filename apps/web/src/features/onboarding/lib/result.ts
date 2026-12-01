import type {
  CalculateRefinancingResponse,
  CalculateRefinancingRequest,
} from '@finobo/api-contracts/generated/client'

import { PURPOSE_OPTIONS, type PurposeOption } from './purpose-options'

interface LoanSnapshot {
  monthlyPayment: number
  totalDebt: number
  loanCount: number
}

/**
 * The result page's figures, read from the calculator run the economic check already made.
 *
 * Hand-kept until the result endpoint returns them: the levels below. The flowchart "Hvilket tal
 * står først i hero?" (Paper, section 2) puts them on the server, and no field carries them yet.
 * - Equity is measured on the calculator's loan-to-value after the refinancing.
 * - Savings is measured on `yearlySavings`, which the API rounds up to the whole 1.000, so a
 *   saving of 200 kr. would read "op til 1.000 kr."; below 5.000 it counts as none.
 */
export interface OnboardingResult {
  /** Whole kroner. High below 60 % loan-to-value, low at 60–79 %, none at 80 % and above. */
  equity: { amount: number; level: 'high' | 'low' | 'none' }
  /** A fraction, so 0.5735 is 57,35 %. */
  loanToValue: number
  /** Whole kroner a year. Very high above 24.000, high above 10.800, none below 5.000. */
  savings: { amount: number; monthly: number; level: 'veryHigh' | 'high' | 'low' | 'none' }
  today: LoanSnapshot
  proposed: LoanSnapshot
}

export function toOnboardingResult(
  request: CalculateRefinancingRequest,
  calculation: CalculateRefinancingResponse,
): OnboardingResult {
  const totalDebt = request.loans.reduce((sum, loan) => sum + loan.remainingDebt, 0)
  const { loanToValue } = calculation
  const yearly = calculation.yearlySavings
  return {
    equity: {
      amount: calculation.freeEquity,
      level:
        calculation.freeEquity <= 0 || loanToValue >= 0.8
          ? 'none'
          : loanToValue >= 0.6
            ? 'low'
            : 'high',
    },
    loanToValue,
    savings: {
      amount: yearly,
      monthly: calculation.monthlySavings,
      level:
        yearly < 5_000 ? 'none' : yearly > 24_000 ? 'veryHigh' : yearly > 10_800 ? 'high' : 'low',
    },
    today: {
      monthlyPayment: calculation.currentMonthlyPayment,
      totalDebt,
      loanCount: calculation.currentLoanCount,
    },
    proposed: {
      monthlyPayment: calculation.newMonthlyPayment,
      totalDebt: totalDebt - calculation.debtReduction,
      loanCount: calculation.newLoanCount,
    },
  }
}

/** `move` is too complex for one figure, so it never leads one. */
export type HeroPurpose = Exclude<PurposeOption, 'move'>

export type HeroMetric =
  { kind: 'equity'; amount: number } | { kind: 'savings'; amount: number; per: 'month' | 'year' }

/**
 * `figure` puts the primary metric first and largest, in the words of the purpose that decided it.
 * `withYou` and `move` show no figure and lead to the call.
 */
export type ResultHero =
  | { kind: 'figure'; purpose: HeroPurpose; primary: HeroMetric; secondary: HeroMetric | null }
  | { kind: 'withYou' }
  | { kind: 'move' }

/**
 * Which metric each purpose leads with, per Paper's "Formål styrer metrikken". `PURPOSE_OPTIONS` is
 * in priority order, so with several purposes the first selected one decides.
 */
const PRIMARY = {
  renovation: 'equity',
  investing: 'combo',
  room: 'savings',
  purchase: 'combo',
  overview: 'savings',
} as const satisfies Record<HeroPurpose, 'equity' | 'savings' | 'combo'>

// Combo compares the two levels on one scale, where very high and high savings count the same.
const TIER = { veryHigh: 2, high: 2, low: 1, none: 0 } as const

export function resolveResultHero(
  options: readonly PurposeOption[],
  { equity, savings }: Pick<OnboardingResult, 'equity' | 'savings'>,
): ResultHero {
  // No purpose, or only the user's own words, counts as overview.
  const purpose = PURPOSE_OPTIONS.find((o) => options.includes(o)) ?? 'overview'
  if (purpose === 'move') return { kind: 'move' }
  const lead = PRIMARY[purpose]
  const metrics = {
    equity: equity.level === 'none' ? null : { kind: 'equity' as const, amount: equity.amount },
    savings:
      savings.level === 'none'
        ? null
        : savings.level === 'veryHigh'
          ? { kind: 'savings' as const, amount: savings.monthly, per: 'month' as const }
          : { kind: 'savings' as const, amount: savings.amount, per: 'year' as const },
  }
  const equityFirst =
    lead === 'combo'
      ? // The higher level leads; a tie at high goes to savings, a tie at low to equity.
        TIER[equity.level] > TIER[savings.level] ||
        (TIER[equity.level] === TIER[savings.level] && TIER[equity.level] === 1)
      : lead === 'equity'
  const [primary, secondary] = equityFirst
    ? [metrics.equity, metrics.savings]
    : [metrics.savings, metrics.equity]
  // A primary without a level swaps with the secondary; with neither, the hero shows no figure.
  if (primary) return { kind: 'figure', purpose, primary, secondary }
  if (secondary) return { kind: 'figure', purpose, primary: secondary, secondary: null }
  return { kind: 'withYou' }
}
