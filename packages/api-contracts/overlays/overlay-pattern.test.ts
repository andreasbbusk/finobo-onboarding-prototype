import { readFileSync, readdirSync } from 'node:fs'
import { dirname, join, resolve, sep } from 'node:path'
import { fileURLToPath } from 'node:url'

import { describe, expect, it } from 'vitest'
import * as zod from 'zod'

import {
  FIXTURE_BLOB_MAX_JSON_LENGTH,
  fixtureLeafSchema,
  fixtureParentOneSchema,
  fixtureParentTwoSchema,
} from '../__fixtures__/overlay'
import {
  CreateFixtureInlineBody,
  CreateFixtureInlineResponse,
  FixtureLeaf,
  FixtureParentOne,
  FixtureScalars,
  FixtureShape,
} from '../__fixtures__/generated/contract-shapes.zod'
import {
  EnrichAddressResponse,
  EnrichedProperty,
  EnrichedPropertyInput,
  HealthResponse,
  UpdatePasswordRequest,
  UpdatePersonRequest,
} from '../generated/contracts.zod'
import orvalConfig from '../orval.config'
import {
  ENRICHMENT_DATA_MAX_JSON_LENGTH,
  confirmPasswordResetFormSchema,
  confirmSignUpFormSchema,
  createAccountRequestSchema,
  enrichAddressResponseSchema,
  enrichedPropertyInputSchema,
  enrichedPropertySchema,
  calculateRefinancingRequestSchema,
  updatePasswordRequestSchema,
  updatePersonRequestSchema,
} from './index'

const packageRoot = join(dirname(fileURLToPath(import.meta.url)), '..')

const oversizedBlob = { padding: 'x'.repeat(FIXTURE_BLOB_MAX_JSON_LENGTH) }

describe('the overlay pattern', () => {
  it('enforces the rule the generated leaf cannot carry', () => {
    expect(FixtureLeaf.safeParse({ blob: oversizedBlob }).success).toBe(true)
    expect(fixtureLeafSchema.safeParse({ blob: oversizedBlob }).success).toBe(false)
    expect(fixtureLeafSchema.safeParse({ blob: { padding: 'x' } }).success).toBe(true)
  })

  // The hazard, stated as a passing assertion rather than as a comment: the
  // generated parent captured the unrefined leaf const, so the overlay's rule
  // does not reach it.
  it('does NOT reach a generated parent that embeds the leaf', () => {
    expect(FixtureParentOne.safeParse({ leaf: { blob: oversizedBlob } }).success).toBe(true)
  })

  it('reaches it once the parent is re-composed with .extend()', () => {
    expect(fixtureParentOneSchema.safeParse({ leaf: { blob: oversizedBlob } }).success).toBe(false)
    expect(
      fixtureParentTwoSchema.safeParse({ leaf: { blob: oversizedBlob }, label: 'x' }).success,
    ).toBe(false)
    expect(
      fixtureParentTwoSchema.safeParse({ leaf: { blob: { padding: 'x' } }, label: 'x' }).success,
    ).toBe(true)
  })

  it('keeps every other property of the parent it re-composed', () => {
    expect(fixtureParentTwoSchema.safeParse({ leaf: { blob: {} } }).success).toBe(false)
    expect(
      fixtureParentTwoSchema.safeParse({ leaf: { blob: {} }, label: 'x', extra: 1 }).success,
    ).toBe(false)
  })
})

describe('the at-least-one-key overlay on PATCH /person', () => {
  it('enforces the rule the generated schema cannot carry', () => {
    // The generated half is the pairing: it accepts the empty patch, so the
    // rejection below is the overlay's and not something orval already did.
    expect(UpdatePersonRequest.safeParse({}).success).toBe(true)
    expect(updatePersonRequestSchema.safeParse({}).success).toBe(false)
  })

  it('accepts a patch that carries one field, null included', () => {
    expect(updatePersonRequestSchema.safeParse({ city: 'Aarhus' }).success).toBe(true)
    expect(updatePersonRequestSchema.safeParse({ city: null }).success).toBe(true)
  })

  it('keeps the generated field constraints', () => {
    expect(updatePersonRequestSchema.safeParse({ first_name: '' }).success).toBe(false)
    expect(updatePersonRequestSchema.safeParse({ zip_code: 999 }).success).toBe(false)
    expect(updatePersonRequestSchema.safeParse({ first_name: null }).success).toBe(false)
  })
})

describe('the enrichment-blob overlay on POST /address/enrich', () => {
  /** An enrichmentData record whose JSON.stringify length is exactly `length`. */
  const blobOfLength = (length: number) => ({ pad: 'x'.repeat(length - 10) })

  const property = {
    address: 'Njalsgade 21',
    zipCode: 2300,
    city: 'København S',
    propertyType: 'Ejerlejlighed',
    squareMeters: 92,
    estimatedValue: 3_850_000,
    bbrNumber: '100012345',
  }

  const answer = { property, registeredLoans: [], suggestedBank: null }

  it('enforces the rule the generated leaf cannot carry', () => {
    const oversized = {
      ...property,
      enrichmentData: blobOfLength(ENRICHMENT_DATA_MAX_JSON_LENGTH + 1),
    }

    // The generated half is the pairing: it accepts the oversized blob, so the
    // rejection below is the overlay's and not something orval already did.
    expect(EnrichedProperty.safeParse(oversized).success).toBe(true)
    expect(enrichedPropertySchema.safeParse(oversized).success).toBe(false)
  })

  it('accepts a blob serializing to exactly the cap, and an absent one', () => {
    const atCap = blobOfLength(ENRICHMENT_DATA_MAX_JSON_LENGTH)
    expect(JSON.stringify(atCap)).toHaveLength(ENRICHMENT_DATA_MAX_JSON_LENGTH)

    expect(enrichedPropertySchema.safeParse({ ...property, enrichmentData: atCap }).success).toBe(
      true,
    )
    expect(enrichedPropertySchema.safeParse(property).success).toBe(true)
  })

  // The hazard, on the real shape: the generated response captured the unrefined
  // leaf const, so the overlay's rule does not reach it until it is re-composed.
  it('does NOT reach the generated response, and does once it is re-composed', () => {
    const oversized = {
      ...answer,
      property: { ...property, enrichmentData: blobOfLength(ENRICHMENT_DATA_MAX_JSON_LENGTH + 1) },
    }

    expect(EnrichAddressResponse.safeParse(oversized).success).toBe(true)
    expect(enrichAddressResponseSchema.safeParse(oversized).success).toBe(false)
    expect(enrichAddressResponseSchema.safeParse(answer).success).toBe(true)
  })

  it('keeps the generated field constraints and the strict object', () => {
    expect(enrichedPropertySchema.safeParse({ ...property, zipCode: 999 }).success).toBe(false)
    expect(enrichedPropertySchema.safeParse({ ...property, grewAField: 1 }).success).toBe(false)
    expect(enrichAddressResponseSchema.safeParse({ ...answer, grewAField: 1 }).success).toBe(false)
  })

  // The response leaf is strict and has no value source, so the request bodies need their own.
  it('caps the copy the create-account and calculation bodies carry, with its value source', () => {
    const corrected = { ...property, estimatedValueSource: 'user_input' }
    const oversized = {
      ...corrected,
      enrichmentData: blobOfLength(ENRICHMENT_DATA_MAX_JSON_LENGTH + 1),
    }

    expect(EnrichedPropertyInput.safeParse(oversized).success).toBe(true)
    expect(enrichedPropertyInputSchema.safeParse(oversized).success).toBe(false)
    expect(enrichedPropertyInputSchema.safeParse(corrected).success).toBe(true)
    expect(createAccountRequestSchema.shape.property).toBe(enrichedPropertyInputSchema)
    expect(calculateRefinancingRequestSchema.shape.property).toBe(enrichedPropertyInputSchema)
  })
})

describe('the password-confirmation overlay on PATCH /auth/password', () => {
  const matching = { password: 'new-password-123', confirm: 'new-password-123' }
  const mismatched = { password: 'new-password-123', confirm: 'noget-andet-456' }

  it('enforces the rule the generated schema cannot carry', () => {
    // The generated half is the pairing: it accepts the mismatch, so the rejection
    // below is the overlay's and not something orval already did.
    expect(UpdatePasswordRequest.safeParse(mismatched).success).toBe(true)
    expect(updatePasswordRequestSchema.safeParse(mismatched).success).toBe(false)
    expect(updatePasswordRequestSchema.safeParse(matching).success).toBe(true)
  })

  it('reports the failure against the confirmation field, with the contract message', () => {
    const failure = updatePasswordRequestSchema.safeParse(mismatched)

    expect(failure.success).toBe(false)
    expect(failure.error?.issues[0]?.path).toEqual(['confirm'])
    expect(failure.error?.issues[0]?.message).toBe('passwords_do_not_match')
  })

  it('keeps the generated field constraints and the strict object', () => {
    expect(
      updatePasswordRequestSchema.safeParse({ password: 'kort', confirm: 'kort' }).success,
    ).toBe(false)
    expect(updatePasswordRequestSchema.safeParse({ password: 'new-password-123' }).success).toBe(
      false,
    )
    expect(updatePasswordRequestSchema.safeParse({ ...matching, grewAField: 1 }).success).toBe(
      false,
    )
  })
})

describe('the reset-form overlay on POST /auth/forgot-password/confirm', () => {
  const step = { code: '12345678', password: 'new-password-123', confirm: 'new-password-123' }

  it('accepts the step without a flow id and keeps the confirmation check', () => {
    expect(confirmPasswordResetFormSchema.safeParse(step).success).toBe(true)
    const failure = confirmPasswordResetFormSchema.safeParse({
      ...step,
      confirm: 'noget-andet-456',
    })
    expect(failure.error?.issues[0]?.path).toEqual(['confirm'])
  })
})

describe('the signup-form overlay on POST /auth/signup/confirm', () => {
  it('accepts an eight-character code without a flow id', () => {
    expect(confirmSignUpFormSchema.safeParse({ code: '12345678' }).success).toBe(true)
  })

  it.each(['1234567', '123456789'])('rejects the code %s', (code) => {
    expect(confirmSignUpFormSchema.safeParse({ code }).success).toBe(false)
  })
})

describe('the Zod 4 ordering trap', () => {
  const base = zod.strictObject({ password: zod.string(), confirm: zod.string() })

  it('throws at runtime — not at compile time — on .refine().partial()', () => {
    const refined = base.refine((value) => value.password === value.confirm)
    expect(() => refined.partial()).toThrow(
      /\.partial\(\) cannot be used on object schemas containing refinements/,
    )
  })

  it('accepts the safe order, .partial().refine()', () => {
    const schema = base
      .partial()
      .refine((value) => Object.keys(value).length > 0, { message: 'at least one field' })
    expect(schema.safeParse({}).success).toBe(false)
    expect(schema.safeParse({ password: 'x' }).success).toBe(true)
  })

  it('preserves the refinement through .extend(), so re-composition is safe', () => {
    const refined = base.refine((value) => value.password === value.confirm)
    const extended = refined.extend({ token: zod.string() })
    expect(extended.safeParse({ password: 'a', confirm: 'b', token: 't' }).success).toBe(false)
    expect(extended.safeParse({ password: 'a', confirm: 'a', token: 't' }).success).toBe(true)
  })
})

describe('N10 — strictObject, responses included', () => {
  // The acceptance criterion, on the one real endpoint that exists: a response
  // that grew a field fails against the schema generated before it grew. The
  // emitter writes no `additionalProperties: false`, so this comes from orval's
  // `strict` option and from nothing in the document.
  it('rejects a response field the API grew but the contract has not seen', () => {
    expect(HealthResponse.safeParse({ status: 'ok' }).success).toBe(true)
    expect(HealthResponse.safeParse({ status: 'ok', uptimeSeconds: 3 }).success).toBe(false)
  })

  it('rejects an unknown key on a fixture response schema', () => {
    const valid = {
      amount: 1,
      email: 'a@b.dk',
      code: '123456',
      source: 'user_input',
      isConfirmed: true,
    }
    expect(FixtureScalars.safeParse(valid).success).toBe(true)
    expect(FixtureScalars.safeParse({ ...valid, grewAField: 1 }).success).toBe(false)
  })

  // Every other shape in the fixture is a `$ref`, and a `$ref` response takes
  // its strictness from the component, which `strict.body` governs. An inline
  // response is the only place `strict.response` has anything to act on, so
  // without these two the option reads as inert and a maintainer trimming it
  // would drop N10 on every inline response the API ever emits.
  it('rejects an unknown key on an INLINE response schema', () => {
    expect(CreateFixtureInlineResponse.safeParse({ accepted: true }).success).toBe(true)
    expect(CreateFixtureInlineResponse.safeParse({ accepted: true, grewAField: 1 }).success).toBe(
      false,
    )
  })

  it('rejects an unknown key on an INLINE request body schema', () => {
    expect(CreateFixtureInlineBody.safeParse({ reference: 'r' }).success).toBe(true)
    expect(CreateFixtureInlineBody.safeParse({ reference: 'r', grewAField: 1 }).success).toBe(false)
  })

  it('keeps the constraints that are the whole reason generation is not types-only', () => {
    const valid = {
      amount: 1,
      email: 'a@b.dk',
      code: '123456',
      source: 'user_input',
      isConfirmed: true,
    }
    expect(FixtureScalars.safeParse({ ...valid, amount: 0 }).success).toBe(false)
    expect(FixtureScalars.safeParse({ ...valid, amount: 50_000_001 }).success).toBe(false)
    expect(FixtureScalars.safeParse({ ...valid, email: 'not-an-email' }).success).toBe(false)
    expect(FixtureScalars.safeParse({ ...valid, code: '12345' }).success).toBe(false)
    expect(FixtureScalars.safeParse({ ...valid, code: 'abcdef' }).success).toBe(false)
    expect(FixtureScalars.safeParse({ ...valid, source: 'nope' }).success).toBe(false)
    expect(FixtureScalars.safeParse({ ...valid, isConfirmed: false }).success).toBe(false)
    expect(FixtureScalars.safeParse({ ...valid, interestRate: 101 }).success).toBe(false)
    expect(FixtureScalars.safeParse({ ...valid, interestRate: 4.25 }).success).toBe(true)
    expect(FixtureScalars.safeParse({ ...valid, note: null }).success).toBe(true)
  })
})

describe('generateDiscriminatedUnion', () => {
  // A plain union answers one invalid_union issue holding every member's, so a form cannot tell
  // which field of the chosen kind is wrong.
  it('reports the issues of the member the discriminator names', () => {
    const failure = FixtureShape.safeParse({ kind: 'circle', side: 1 })

    expect(failure.error?.issues.map((issue) => [issue.code, issue.path])).toEqual([
      ['invalid_type', ['radius']],
      ['unrecognized_keys', []],
    ])
  })
})

describe('what keeps a regeneration from eating hand edits', () => {
  const generatedTrees = [
    join(packageRoot, 'generated'),
    join(packageRoot, '__fixtures__', 'generated'),
  ]

  it('marks every generated file as generated, so a hand edit is visible in review', () => {
    for (const tree of generatedTrees) {
      for (const entry of readdirSync(tree)) {
        expect(readFileSync(join(tree, entry), 'utf8')).toMatch(/Do not edit manually/)
      }
    }
  })

  // The converse, and the half a hard-coded path list cannot check: an overlay
  // is only safe while no generator is aimed at the directory holding it. This
  // reads the targets out of the config rather than restating them, so pointing
  // a project at `overlays/` — or anywhere else outside a generated tree — fails
  // here instead of being discovered when a regeneration eats a hand-written
  // rule. The other direction, a hand-written file appearing *inside* a
  // generated tree, is what the banner assertion above catches.
  it('aims every orval project at a tree the generator owns', () => {
    const projects = Object.entries(orvalConfig)
    expect(projects.length).toBeGreaterThan(0)

    for (const [name, options] of projects) {
      const output = options.output
      const target = typeof output === 'string' ? output : output?.target
      expect(target, `orval project "${name}" declares no output target`).toBeTypeOf('string')

      const resolved = resolve(packageRoot, String(target))
      expect(
        generatedTrees.some((tree) => resolved.startsWith(tree + sep)),
        `orval project "${name}" writes ${resolved}, which no generated tree contains`,
      ).toBe(true)
    }
  })
})
