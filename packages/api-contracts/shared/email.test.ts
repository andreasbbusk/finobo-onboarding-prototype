import { regexes } from 'zod/v4/core'
import { describe, expect, it } from 'vitest'

/**
 * The literal behind `z.email()`, committed as a regex literal so both runtimes can
 * pin it — a string literal would carry JS backslash escaping, which a reader in
 * another language cannot compare against without re-implementing that escaping.
 *
 * The .NET DTO cannot call `z.email()`, and `[EmailAddress]` is materially laxer —
 * it accepts `a@b` and `a@b.dk.`, which the contract rejects — so the API would
 * publish `format: email`, orval would generate a strict client from it, and the
 * server would enforce something weaker. The port therefore carries this pattern
 * as a `[RegularExpression]`, and the two halves are pinned in the two places that
 * can see them: this test proves the literal still matches Zod, and
 * `CrossLanguageContractTests` proves the C# constant still matches this file.
 *
 * Splitting it that way is not ceremony. The `dotnet` CI job runs no
 * `pnpm install`, so a C# test reading Zod out of `node_modules` passes locally and
 * fails in CI — which is exactly how this file came to exist, on 2026-08-23.
 *
 * The escapes `no-useless-escape` objects to are Zod's, not ours. `.source` is
 * compared as a string, so dropping `\.` or `\-` inside a character class would
 * still match the same addresses and stop matching the same spelling — which is
 * the whole subject of this file. They are load-bearing here; the rule is not.
 */
export const ZOD_EMAIL_PATTERN =
  // eslint-disable-next-line no-useless-escape
  /^(?:[A-Za-z0-9_'+\-]+\.)*[A-Za-z0-9_'+\-]*[A-Za-z0-9_+-]@(?:[A-Za-z0-9][A-Za-z0-9\-]*\.)+[A-Za-z]{2,}$/

describe('the email pattern the .NET port mirrors', () => {
  it('is still the one zod compiles', () => {
    expect(regexes.email.source).toBe(ZOD_EMAIL_PATTERN.source)
  })
})
