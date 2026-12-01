import { describe, expect, it } from 'vitest'

import { isIncomeComplete } from '../lib/income'

describe('isIncomeComplete', () => {
  it('asks only the first adult in a household of one, and takes a salary of zero', () => {
    expect(isIncomeComplete({ adult1: 0, adult2: null }, { adults: 1, children: 0 })).toBe(true)
    expect(isIncomeComplete({ adult1: null, adult2: 40_000 }, { adults: 1, children: 0 })).toBe(
      false,
    )
  })

  it('asks both adults in a household of two', () => {
    const household = { adults: 2, children: 1 }
    expect(isIncomeComplete({ adult1: 38_000, adult2: null }, household)).toBe(false)
    expect(isIncomeComplete({ adult1: 38_000, adult2: 41_000 }, household)).toBe(true)
  })
})
