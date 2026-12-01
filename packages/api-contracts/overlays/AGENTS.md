# AGENTS.md — packages/api-contracts/overlays

The hand-written rules OpenAPI cannot express, and the two hazards in composing them with generated schemas.

## Overlays: the rules OpenAPI cannot express

Generated files must stay **fully** generated. A `.refine()` added to
`generated/` survives exactly until the next regeneration, so it goes in
`overlays/` instead, which no generator writes. Three rules are overlaid: at least one
key on the `PATCH /person` body, the size cap on the enrichment blob, and the password
policy and match on `PATCH /auth/password`. Read `overlays/index.ts` before adding
another — it carries the two hazards, both proven in `overlays/overlay-pattern.test.ts`:

- **A refine on a leaf does not reach its generated parents.** With
  `generateReusableSchemas`, a parent references the leaf's _const_, so a new
  binding leaves every parent pointing at the unrefined original. Every parent has
  to be re-composed with `.extend()`. `EnrichAddressResponse` embeds `EnrichedProperty`, and
  `CreateAccountRequest` and `CalculateRefinancingRequest` embed `EnrichedPropertyInput`, all
  re-composed; every future parent has to be too, and nothing fails if it is not.
- **`.refine()` before `.partial()` throws at runtime, not at compile time.**
  Zod 4 rejects `.partial()` on an object carrying refinements, and an overlay is
  evaluated at import, so the crash lands on load. `.partial().refine()` is the
  safe order; `.extend()` preserves refinements either way.
