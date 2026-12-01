import { defineConfig } from 'orval'

/**
 * The contract pipeline's client half: `apps/api/openapi.json` in, Zod schemas
 * and a typed fetch client out. `shared/` and `overlays/` hold what the spec cannot carry.
 *
 * `zodOptions` and `mode` are shared with the fixture project below so the two
 * cannot drift — a fixture that proves a property under different settings
 * proves nothing about the settings we ship.
 */

/**
 * Decision N10: `strictObject` everywhere, responses included, so an unexpected field fails
 * the parse at once instead of drifting through unnoticed (the emitter never writes
 * `additionalProperties: false` on its own). `body` does most of the work, since
 * `generateReusableSchemas` puts components on that path. `response` looks inert while every
 * response here is a `$ref`, but the fixture's inline response needs it on, or
 * `overlay-pattern.test.ts` fails.
 *
 * `generateDiscriminatedUnion` turns a schema with a `discriminator` into `discriminatedUnion`, so a
 * failed parse reports the issues of the member its discriminator names rather than every member's.
 */
const zodOptions = {
  version: 4,
  generateReusableSchemas: true,
  generateDiscriminatedUnion: true,
  strict: {
    param: true,
    query: true,
    header: true,
    body: true,
    response: true,
  },
} as const

/**
 * `mode: 'split'` and `mode: 'tags-split'` are unusable here: with `generateReusableSchemas`
 * they emit the shared file without its `zod` import, which `override.header` cannot repair.
 */
const mode = 'single' as const

export default defineConfig({
  // Zod schemas. Non-negotiable: types-only generation would silently delete
  // input validation from a fintech funnel.
  contractsZod: {
    input: { target: '../../apps/api/openapi.json' },
    output: {
      mode,
      client: 'zod',
      target: './generated/contracts.zod.ts',
      override: { zod: zodOptions },
    },
  },

  // The typed fetch client. `includeHttpResponseReturnType: false` collapses the
  // generated signature onto the `apiFetch<T>` shape — `Promise<T>` rather
  // than `Promise<{ data, status, headers }>`. The mutator is hand-written, so
  // the generator never writes the error path and `ApiError`'s typed `code`
  // survives generation.
  //
  // `forceSuccessResponse` stays off: with the response wrapper off there is no
  // union for it to strip, and turning it on emits a reference to an undeclared
  // `HealthResponseSuccess`, so the output does not compile (TS2304, orval 8.24.0
  // and 8.25.0).
  contractsClient: {
    input: { target: '../../apps/api/openapi.json' },
    output: {
      mode,
      client: 'fetch',
      target: './generated/contracts.ts',
      override: {
        mutator: { path: './client/api-fetch.ts', name: 'apiFetch' },
        fetch: {
          includeHttpResponseReturnType: false,
          forceSuccessResponse: false,
        },
      },
    },
  },

  // A fixture document, not the application's: it carries every shape this
  // pipeline must preserve, so each emitter behaviour stays pinned whether or not
  // the real document uses it. Same options as the real projects above, same
  // generated-drift gate.
  fixtureZod: {
    input: { target: './__fixtures__/contract-shapes.openapi.json' },
    output: {
      mode,
      client: 'zod',
      target: './__fixtures__/generated/contract-shapes.zod.ts',
      override: { zod: zodOptions },
    },
  },
})
