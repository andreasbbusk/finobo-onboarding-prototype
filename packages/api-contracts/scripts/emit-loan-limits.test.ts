import { describe, expect, it } from 'vitest'

import {
  collectLoanLimits,
  renderLoanLimitsModule,
  type LoanLimitsSourceDocument,
} from './emit-loan-limits'

const withLoans = (...tables: Record<string, number>[]): LoanLimitsSourceDocument => ({
  components: {
    schemas: Object.fromEntries(
      tables.map((table, index) => [
        `Request${index}`,
        { properties: { loans: { type: 'array', 'x-max-loans-per-category': table } } },
      ]),
    ),
  },
})

describe('collectLoanLimits', () => {
  it('returns the one table every schema carrying loans publishes', () => {
    expect(collectLoanLimits(withLoans({ a: 3, b: 2 }, { a: 3, b: 2 }))).toEqual({ a: 3, b: 2 })
  })

  it('refuses a document that publishes no table', () => {
    expect(() => collectLoanLimits(withLoans())).toThrow('found 0')
  })

  it('refuses two schemas that publish different tables', () => {
    expect(() => collectLoanLimits(withLoans({ a: 3 }, { a: 4 }))).toThrow('found 2')
  })
})

describe('renderLoanLimitsModule', () => {
  it('writes the table as one constant, a line per category', () => {
    expect(renderLoanLimitsModule(withLoans({ a: 3, b: 2 }), 'spec.json')).toContain(
      'export const MAX_LOANS_PER_CATEGORY = {\n  a: 3,\n  b: 2,\n} as const\n',
    )
  })
})
