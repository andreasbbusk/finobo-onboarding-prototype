import type { EnrichedProperty } from '@finobo/api-contracts/generated/client'

/**
 * A client rule from Paper, not the API's. `create-account` accepts a null type, area and value, and
 * the calculator needs only a value above zero and a postcode.
 */
export function isPropertyComplete(property: EnrichedProperty | null): boolean {
  return (
    property !== null &&
    property.propertyType !== null &&
    property.squareMeters !== null &&
    property.estimatedValue !== null
  )
}
