import { createHmac } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

import { describe, expect, it } from 'vitest'

import {
  ONBOARDING_PROOF_PURPOSE,
  otpChallengePayloadSchema,
  phoneVerifiedPayloadSchema,
} from './onboarding-cookies'

/**
 * The cross-runtime vectors for the onboarding HMAC proof chain.
 *
 * Read from disk rather than imported, so the file this asserts against is the
 * same bytes `RepositorySources.OnboardingProofVectors` hands the .NET suite —
 * a JSON import would go through the bundler and could differ.
 */
const VECTORS_PATH = fileURLToPath(new URL('./onboarding-proof.vectors.json', import.meta.url))

type EncodeVector = {
  name: string
  kind: string
  phone: string
  codeHash?: string
  exp: number
  token: string
  payload: string
}

type RejectVector = { name: string; kind: string; token: string }

const vectors = JSON.parse(readFileSync(VECTORS_PATH, 'utf8')) as {
  secret: string
  encode: EncodeVector[]
  reject: RejectVector[]
}

/**
 * The Node half of the proof chain's signature, frozen on purpose.
 *
 * It is deliberately not a call into shared code: its whole job is to be a second,
 * independent implementation. `OnboardingProofCodec` in `FinoboPlatform.Core` signs
 * the same payloads in C#, and both are held to the vectors in the JSON beside this
 * file. If this ever delegated to the same helper the API uses, the two sides could
 * agree while both being wrong, and the vectors would stop meaning anything.
 *
 * So it does not get "kept in sync". A change to how the API signs must fail here.
 */
function sign(payload: string): string {
  return `${payload}.${createHmac('sha256', vectors.secret).update(payload).digest('base64url')}`
}

/**
 * These vectors are the specification the .NET codec is held to, so they are worth
 * more scrutiny than a fixture. Nothing here proves the port correct — it proves
 * the file still says what Node says, which is what makes the .NET assertions mean
 * anything.
 */
describe('the onboarding proof vectors', () => {
  it.each(vectors.encode.map((vector) => [vector.name, vector] as const))(
    'still matches what node:crypto signs — %s',
    (_name, vector) => {
      expect(sign(vector.payload)).toBe(vector.token)
    },
  )

  /**
   * `purpose` last is trap 1, and it is invisible in a round-trip: a writer that
   * emitted it first would still read its own tokens back. Asserted on the bytes
   * because that is the only place it shows.
   */
  it.each(vectors.encode.map((vector) => [vector.name, vector] as const))(
    'writes purpose last, which is the byte order the payload is signed in — %s',
    (_name, vector) => {
      const keys = [...vector.payload.matchAll(/"([a-zA-Z]+)":/g)].map(([, key]) => key)

      expect(keys.at(-1)).toBe('purpose')
      expect(keys).toEqual(
        vector.kind === ONBOARDING_PROOF_PURPOSE.OTP_CHALLENGE
          ? ['phone', 'codeHash', 'exp', 'purpose']
          : ['phone', 'exp', 'purpose'],
      )
    },
  )

  /** The signature is unpadded base64url — trap 2. `=`, `+` and `/` never appear. */
  it.each(vectors.encode.map((vector) => [vector.name, vector] as const))(
    'signs with unpadded base64url — %s',
    (_name, vector) => {
      expect(vector.token.slice(vector.payload.length + 1)).toMatch(/^[A-Za-z0-9_-]{43}$/)
    },
  )

  it('carries a payload whose only dot is inside a value, or the split would be untested', () => {
    const embedded = vectors.encode.filter(
      (vector) => vector.payload.includes('.') && vector.kind === 'phone_verified',
    )

    expect(embedded.length).toBeGreaterThan(0)
  })

  it.each(vectors.encode.map((vector) => [vector.name, vector] as const))(
    'parses back through the contract schema it belongs to — %s',
    (_name, vector) => {
      const schema =
        vector.kind === ONBOARDING_PROOF_PURPOSE.OTP_CHALLENGE
          ? otpChallengePayloadSchema
          : phoneVerifiedPayloadSchema

      expect(schema.safeParse(JSON.parse(vector.payload)).success).toBe(true)
    },
  )

  /**
   * Every rejection is a rejection for the reason it claims: either the signature
   * does not hold, or it holds and the payload fails its schema. Without this the
   * reject set could quietly fill up with tokens that are merely malformed, and the
   * .NET side would be asserting against nothing.
   */
  it.each(vectors.reject.map((vector) => [vector.name, vector] as const))(
    'is unacceptable for a stated reason — %s',
    (_name, vector) => {
      const separator = vector.token.lastIndexOf('.')
      const payload = separator > 0 ? vector.token.slice(0, separator) : null
      const signed = payload !== null && sign(payload) === vector.token

      if (!signed) return

      const schema =
        vector.kind === ONBOARDING_PROOF_PURPOSE.OTP_CHALLENGE
          ? otpChallengePayloadSchema
          : phoneVerifiedPayloadSchema
      const parsed: unknown = JSON.parse(payload)

      expect(schema.safeParse(parsed).success).toBe(false)
    },
  )

  /**
   * Both purpose-confusion directions are present. Only one of them is dangerous —
   * a caller holds a challenge token legitimately, so a codec ignoring `purpose`
   * lets them present it as a verified phone and skip the OTP entirely — and a set
   * carrying only the harmless direction would look identical.
   */
  it('covers replaying each token as the other', () => {
    const replays = vectors.reject.filter((vector) => {
      const separator = vector.token.lastIndexOf('.')
      if (separator <= 0) return false

      // Not every reject vector carries parseable JSON — one of them is a token
      // with a leading separator precisely so the split is tested there too.
      let parsed: unknown
      try {
        parsed = JSON.parse(vector.token.slice(0, separator))
      } catch {
        return false
      }

      return (
        typeof parsed === 'object' &&
        parsed !== null &&
        'purpose' in parsed &&
        parsed.purpose !== vector.kind
      )
    })

    expect(replays.map((vector) => vector.kind).sort()).toEqual(['otp_challenge', 'phone_verified'])
  })
})
