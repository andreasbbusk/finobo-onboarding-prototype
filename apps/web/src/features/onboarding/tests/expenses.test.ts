import { describe, expect, it } from 'vitest'

import { estimateRequest } from '../lib/expenses'

describe('estimateRequest', () => {
  it('sends the household and both salaries in a household of two', () => {
    expect(estimateRequest({ adults: 2, children: 2 }, { adult1: 38_000, adult2: 41_000 })).toEqual(
      {
        household: { adults: 2, children: 2 },
        income: { firstAdultGrossMonthlySalary: 38_000, secondAdultGrossMonthlySalary: 41_000 },
      },
    )
  })

  it('leaves out the second salary in a household of one', () => {
    expect(estimateRequest({ adults: 1, children: 0 }, { adult1: 38_000, adult2: 41_000 })).toEqual(
      {
        household: { adults: 1, children: 0 },
        income: { firstAdultGrossMonthlySalary: 38_000 },
      },
    )
  })

  it('sends no income until every adult has a salary', () => {
    expect(estimateRequest({ adults: 1, children: 0 }, { adult1: null, adult2: 41_000 })).toEqual({
      household: { adults: 1, children: 0 },
      income: null,
    })
    for (const income of [
      { adult1: null, adult2: null },
      { adult1: 38_000, adult2: null },
      { adult1: null, adult2: 41_000 },
    ]) {
      expect(estimateRequest({ adults: 2, children: 0 }, income)).toEqual({
        household: { adults: 2, children: 0 },
        income: null,
      })
    }
  })
})
