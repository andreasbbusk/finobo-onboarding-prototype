import { describe, expect, it } from 'vitest'

import cases from '../../../apps/api/pii-redaction.cases.json' with { type: 'json' }
import rulesFile from '../../../apps/api/pii-redaction.json' with { type: 'json' }

import { FILTERED } from './rules'
import { scrub, scrubErrorEvent } from './scrub'

// Linear work on these inputs takes milliseconds; a rule that backtracks quadratically runs into seconds.
const LONG_INPUT_BUDGET_MS = 2000

function nestedToDepth(depth: number, innermost: unknown): unknown {
  return depth === 0 ? innermost : { nested: nestedToDepth(depth - 1, innermost) }
}

describe('scrub', () => {
  it.each(cases.alwaysKeys)('filters the value under the always key %s everywhere', (key) => {
    expect(scrub({ [key]: 'value' })).toStrictEqual({ [key]: FILTERED })
    expect(scrubErrorEvent({ [key]: 'value' })).toStrictEqual({ [key]: FILTERED })
  })

  it.each(cases.personalKeys)(
    'keeps the value under the personal key %s only on an error event',
    (key) => {
      expect(scrub({ [key]: 'value' })).toStrictEqual({ [key]: FILTERED })
      expect(scrubErrorEvent({ [key]: 'value' })).toStrictEqual({ [key]: 'value' })
    },
  )

  it.each(cases.safeKeys)('keeps the value under the safe key %s', (key) => {
    expect(scrub({ [key]: 'value' })).toStrictEqual({ [key]: 'value' })
    expect(scrubErrorEvent({ [key]: 'value' })).toStrictEqual({ [key]: 'value' })
  })

  it.each(cases.payloads)(
    'scrubs $input to the expected output',
    ({ input, expected, expectedOnErrorEvent }) => {
      expect(scrub(input)).toStrictEqual(expected)
      expect(scrubErrorEvent(input)).toStrictEqual(expectedOnErrorEvent)
    },
  )

  it('truncates nesting deeper than 20 levels instead of dropping the payload', () => {
    expect(scrub(nestedToDepth(21, { offerId: 'offer-9' }))).toStrictEqual(
      nestedToDepth(20, FILTERED),
    )
  })

  it('drops a payload it cannot serialize', () => {
    const cyclic: Record<string, unknown> = { offerId: 'offer-9' }
    cyclic.self = cyclic

    expect(scrub(cyclic)).toBeNull()
  })

  it('has a long input for every value rule', () => {
    const rules = [...new Set(cases.longInputs.map((entry) => entry.rule))].sort((a, b) => a - b)

    expect(rules).toStrictEqual(rulesFile.values.map((_, index) => index))
  })

  it.each(cases.longInputs)("scrubs rule $rule's long input in linear time", ({ text, repeat }) => {
    const input = text.repeat(repeat)
    const start = performance.now()

    scrub(input)
    scrubErrorEvent(input)

    expect(performance.now() - start).toBeLessThan(LONG_INPUT_BUDGET_MS)
  })
})
