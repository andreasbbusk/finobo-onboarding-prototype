import { z } from 'zod'

/** Sentry's own redaction placeholder. */
export const FILTERED = '[Filtered]'

/** Where a scrubbed value ships: an error event's own fields keep the personal tier, everything else loses it. */
export type RedactionContext = 'outsideErrorEvent' | 'errorEvent'

// Two decodes read a value encoded twice, as a URL carried inside another URL's query is.
const MAX_DECODES = 2

const PERCENT_ESCAPES = /(?:%[0-9A-Fa-f]{2})+/g

// No 'g' here: test() on a global regex resumes at the previous match and misses escapes.
const PERCENT_ESCAPE = /%[0-9A-Fa-f]{2}/

// ignoreBOM keeps a leading U+FEFF, as .NET's decoder does.
const utf8 = new TextDecoder('utf-8', { ignoreBOM: true })

// Only a single-digit $1 to $9 means the same in .NET and JavaScript; $_ and $10, for example, do not.
const replacement = z
  .string()
  .refine((text) => !/\$(?![1-9](?![0-9]))/.test(text), 'a replacement may use $ only as $1 to $9')

const tieredKeys = z.strictObject({
  always: z.array(z.string()).nonempty(),
  personal: z.array(z.string()).nonempty(),
})

// Strict, so a misspelt, mis-cased or missing field or an unknown tier stops the import instead of dropping a rule.
const rulesFileSchema = z.strictObject({
  keys: z.strictObject({
    exact: tieredKeys,
    queries: z.array(z.string()).nonempty(),
    patterns: tieredKeys,
  }),
  values: z
    .array(
      z.strictObject({
        tier: z.enum(['always', 'personal']),
        pattern: z.string(),
        // The engines fold case differently under i, so a pattern spells each letter's cases out.
        flags: z.string().regex(/^s?$/, "only the flag 's' is supported, at most once"),
        replacement,
      }),
    )
    .nonempty(),
})

/** The rules in a parsed `pii-redaction.json`, each regex compiled once; throws on a malformed file. */
export function parseRules(file: unknown) {
  const { keys, values } = rulesFileSchema.parse(file)
  const alwaysKeys = keyMatcher(keys.exact.always, keys.patterns.always)
  const personalKeys = keyMatcher(keys.exact.personal, keys.patterns.personal)
  const queryKeys = new Set(keys.queries)
  const valueRules = values.map((rule) => ({
    tier: rule.tier,
    pattern: new RegExp(rule.pattern, `${rule.flags}gu`),
    replacement: rule.replacement,
  }))
  // The always tier runs first, so a personal match cannot swallow a secret the always tier would find.
  const alwaysRules = valueRules.filter((rule) => rule.tier === 'always')
  const rulesIn = {
    outsideErrorEvent: [...alwaysRules, ...valueRules.filter((rule) => rule.tier === 'personal')],
    errorEvent: alwaysRules,
  }

  /** True when a value under this key must not ship in this context. */
  function isSensitiveKey(key: string, context: RedactionContext): boolean {
    const normalized = normalizeKey(key)
    return alwaysKeys(normalized) || (context === 'outsideErrorEvent' && personalKeys(normalized))
  }

  /** Redacts PII embedded in free text, applying the value rules to it and to each percent-decoded form. */
  function scrubString(value: string, context: RedactionContext): string {
    // The rules run before each decode too: a decoded %20 or %26 would otherwise end a secret's value early.
    let text = applyValueRules(value, context)
    for (let decodes = 0; decodes < MAX_DECODES && PERCENT_ESCAPE.test(text); decodes++) {
      text = applyValueRules(text.replace(PERCENT_ESCAPES, decodeUtf8), context)
    }
    // Text still encoded could hide a value the rules cannot read, so none of it ships.
    return PERCENT_ESCAPE.test(text) ? FILTERED : text
  }

  /** The query string as it may ship in this context. See `docs/api/shared/telemetry/sentry/pii-scrubber.md`. */
  function scrubQuery(query: string, context: RedactionContext): string {
    const parameters = query.startsWith('?') ? query.slice(1) : query
    const scrubbed = parameters
      .split('&')
      .map((part) => scrubQueryPart(part, context))
      .join('&')
    return parameters.length < query.length ? `?${scrubbed}` : scrubbed
  }

  function scrubQueryPart(part: string, context: RedactionContext): string {
    const equals = part.indexOf('=')
    if (equals === -1) {
      return context === 'errorEvent' || part === '' ? scrubString(part, context) : FILTERED
    }
    // Judged as it ships: an encoded name is a key only once decoded, and one still encoded hides its key.
    const name = scrubString(part.slice(0, equals), context)
    const keepValue =
      context === 'errorEvent' && !isSensitiveKey(name, context) && !name.includes(FILTERED)
    return `${name}=${keepValue ? scrubString(part.slice(equals + 1), context) : FILTERED}`
  }

  function applyValueRules(text: string, context: RedactionContext): string {
    return rulesIn[context].reduce(
      (current, rule) => current.replace(rule.pattern, rule.replacement),
      text,
    )
  }

  return {
    isSensitiveKey,
    /** True when the string under this key is a query string. */
    isQueryKey: (key: string) => queryKeys.has(normalizeKey(key)),
    scrubString,
    scrubQuery,
  }
}

// A key pattern meets only normalized keys, which hold no newline for `$` to differ on.
// No 'g' here: test() on a global regex resumes at the previous match and misses keys.
function keyMatcher(exact: string[], patterns: string[]): (normalizedKey: string) => boolean {
  const exactKeys = new Set(exact)
  const pattern = new RegExp(patterns.map((key) => `(?:${key})`).join('|'), 'u')
  return (normalizedKey) => exactKeys.has(normalizedKey) || pattern.test(normalizedKey)
}

// A run of escapes is one UTF-8 byte sequence. An invalid part becomes U+FFFD, as in .NET.
function decodeUtf8(run: string): string {
  return utf8.decode(Uint8Array.from(run.slice(1).split('%'), (hex) => Number.parseInt(hex, 16)))
}

const KELVIN_SIGN = '\u212A'

const LONG_S = '\u017F'

// ASCII only, stripped before lower-casing, so no Unicode table can make the two runtimes disagree.
// The Kelvin sign and long s are mapped first so `toKen` and `ſecret` are filtered as keys, as in prose.
function normalizeKey(key: string): string {
  return key
    .replaceAll(KELVIN_SIGN, 'k')
    .replaceAll(LONG_S, 's')
    .replace(/[^A-Za-z0-9]/g, '')
    .toLowerCase()
}
