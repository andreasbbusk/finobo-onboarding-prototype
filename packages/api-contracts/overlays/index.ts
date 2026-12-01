/**
 * Rules OpenAPI cannot express, layered onto the generated schemas. See
 * `packages/api-contracts/overlays/AGENTS.md` for the
 * overlay table and the two hazards `overlay-pattern.test.ts` proves.
 */
import {
  EnrichAddressResponse,
  EnrichedProperty,
  EnrichedPropertyInput,
  CalculateRefinancingRequest,
} from '../generated/contracts.zod'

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

/** The same cap on the copy of the property the calculation body echoes back. */
export const enrichedPropertyInputSchema = EnrichedPropertyInput.refine(
  fitsEnrichmentDataCap,
  enrichmentDataTooLarge,
)

/** Re-composed because the generated parent still references the unrefined `EnrichedProperty` leaf. */
export const enrichAddressResponseSchema = EnrichAddressResponse.extend({
  property: enrichedPropertySchema,
})

/** Re-composed for the same reason, around its own leaf. */
export const calculateRefinancingRequestSchema = CalculateRefinancingRequest.extend({
  property: enrichedPropertyInputSchema,
})
