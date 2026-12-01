# AGENTS.md — `packages/api-contracts/__fixtures__`

What the orval fixture document is for and why it describes no real endpoint.

## `__fixtures__/` is not a contract

`__fixtures__/contract-shapes.openapi.json` is a hand-written document carrying the
shapes this pipeline exists to preserve — parameterized paths, reused components,
numeric bounds, emails, enums — generated with the **same** orval options as the real
project, so each emitter behaviour stays pinned whether or not the real document uses
the shape today. It describes no real endpoint and nothing outside this package's tests
reads it.

One shape in it is there for the config rather than for the API:
`createFixtureInline` writes its request body and its response **inline** instead
of as a `$ref`. Every `$ref` response takes its strictness from the component,
which `strict.body` governs, so on a document of nothing but `$ref`s the
`strict.response` option looks inert and a maintainer would be right to trim it.
With an inline response it is load-bearing — `response: false` alone relaxes it
to `zod.object` — and `overlay-pattern.test.ts` fails if it is ever turned off.
