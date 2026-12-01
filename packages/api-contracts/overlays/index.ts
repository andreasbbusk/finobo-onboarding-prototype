/**
 * Rules OpenAPI cannot express, layered onto the generated schemas. See
 * `packages/api-contracts/overlays/AGENTS.md` for the
 * overlay table and the two hazards `overlay-pattern.test.ts` proves.
 */
import { PASSWORD_POLICY_MESSAGE, meetsPasswordPolicy } from '../shared/password'
import {
  ConfirmPasswordResetRequest,
  ConfirmSignUpRequest,
  CreateAccountRequest,
  EnrichAddressResponse,
  EnrichedProperty,
  EnrichedPropertyInput,
  CalculateRefinancingRequest,
  UpdatePasswordRequest,
  UpdatePersonRequest,
} from '../generated/contracts.zod'

/** A patch has to change something; a client-side guard only, `UpdatePersonRequest.Validate` is the authority. */
export const updatePersonRequestSchema = UpdatePersonRequest.refine(
  (value) => Object.keys(value).length > 0,
  { message: 'At least one field must be provided' },
)

/**
 * `CrossLanguageContractTests` pins this number against the C# cap, because JSON Schema cannot
 * express the rule and the spec carries neither.
 */
export const ENRICHMENT_DATA_MAX_JSON_LENGTH = 32_768

/** The opaque enrichment blob crosses a public endpoint in both directions, so it must fit; absent is not a violation. */
const fitsEnrichmentDataCap = (value: { enrichmentData?: unknown }) =>
  value.enrichmentData === undefined ||
  JSON.stringify(value.enrichmentData).length <= ENRICHMENT_DATA_MAX_JSON_LENGTH

const enrichmentDataTooLarge = {
  message: `enrichmentData must serialize to at most ${ENRICHMENT_DATA_MAX_JSON_LENGTH} characters`,
}

export const enrichedPropertySchema = EnrichedProperty.refine(
  fitsEnrichmentDataCap,
  enrichmentDataTooLarge,
)

/** The same cap on the copy of the property the create-account and calculation bodies echo back. */
export const enrichedPropertyInputSchema = EnrichedPropertyInput.refine(
  fitsEnrichmentDataCap,
  enrichmentDataTooLarge,
)

/** Re-composed because the generated parent still references the unrefined `EnrichedProperty` leaf. */
export const enrichAddressResponseSchema = EnrichAddressResponse.extend({
  property: enrichedPropertySchema,
})

/** Re-composed for the same reason as `enrichAddressResponseSchema`, around its own leaf. */
export const createAccountRequestSchema = CreateAccountRequest.extend({
  property: enrichedPropertyInputSchema,
})

/** Re-composed for the same reason, around the same leaf. */
export const calculateRefinancingRequestSchema = CalculateRefinancingRequest.extend({
  property: enrichedPropertyInputSchema,
})

/** The tenant's password policy and the password/confirm match; a client-side guard, the API enforces both itself. */
export const updatePasswordRequestSchema = UpdatePasswordRequest.refine(
  (value) => meetsPasswordPolicy(value.password),
  { message: PASSWORD_POLICY_MESSAGE, path: ['password'] },
).refine((value) => value.password === value.confirm, {
  message: 'passwords_do_not_match',
  path: ['confirm'],
})

/** The signup form's code step: the flow id lives in a cookie, so it is dropped here. */
export const confirmSignUpFormSchema = ConfirmSignUpRequest.omit({ flowId: true })

/** The reset form's code step: the flow id lives in a cookie, so it is dropped before the same two checks. */
export const confirmPasswordResetFormSchema = ConfirmPasswordResetRequest.omit({ flowId: true })
  .refine((value) => meetsPasswordPolicy(value.password), {
    message: PASSWORD_POLICY_MESSAGE,
    path: ['password'],
  })
  .refine((value) => value.password === value.confirm, {
    message: 'passwords_do_not_match',
    path: ['confirm'],
  })
