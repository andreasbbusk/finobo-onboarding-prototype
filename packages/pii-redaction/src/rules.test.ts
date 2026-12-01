import { describe, expect, it } from 'vitest'
import { ZodError } from 'zod'

import { parseRules } from './rules'

const WELL_FORMED =
  '{"keys":{"exact":{"always":["code"],"personal":["email"]},"queries":["querystring"],"patterns":{"always":["token"],"personal":["phone"]}},"values":[{"tier":"always","pattern":"x","flags":"s","replacement":"y"}]}'

function withTier(tier: string): unknown {
  return JSON.parse(WELL_FORMED.replace('"tier":"always"', `"tier":${JSON.stringify(tier)}`))
}

describe('parseRules', () => {
  it('loads the well-formed file', () => {
    expect(
      parseRules(JSON.parse(WELL_FORMED)).isSensitiveKey('accessToken', 'outsideErrorEvent'),
    ).toBe(true)
  })

  it.each([
    ['"flags"', '"flag"', ZodError],
    ['"flags":"s"', '"flags":"g"', ZodError],
    ['"flags":"s"', '"flags":"i"', ZodError],
    ['"flags":"s"', '"flags":"ss"', ZodError],
    ['"tier":"always",', '', ZodError],
    ['["code"]', '[]', ZodError],
    ['"pattern":"x"', '"pattern":"("', SyntaxError],
    ['"keys"', '"KEYS"', ZodError],
    ['"replacement":"y"', '"replacement":"$_"', ZodError],
    ['"replacement":"y"', '"replacement":"$10"', ZodError],
  ])('refuses the file with %s replaced by %s', (original, broken, expected) => {
    const file: unknown = JSON.parse(WELL_FORMED.replace(original, broken))

    expect(() => parseRules(file)).toThrow(expected)
  })

  it('applies the always tier before the personal tier', () => {
    const file: unknown = JSON.parse(
      WELL_FORMED.replace(
        '[{"tier":"always","pattern":"x","flags":"s","replacement":"y"}]',
        '[{"tier":"personal","pattern":"x","flags":"","replacement":"P"},{"tier":"always","pattern":"x","flags":"","replacement":"A"}]',
      ),
    )

    expect(parseRules(file).scrubString('x', 'outsideErrorEvent')).toBe('A')
  })

  it.each([
    'sometimes',
    'Always',
    'ALWAYS',
    'Personal',
    ' always',
    'always ',
    'always, personal',
    'always,personal',
  ])('refuses the tier %j, which is not spelt exactly always or personal', (tier) => {
    expect(() => parseRules(withTier(tier))).toThrow(ZodError)
  })
})
