import type { HousingPayload } from './index.ts'

/** A complete property with nothing registered against it. Invented address. */
export const NO_LOANS = {
  address: 'Fribovej 5, 8000 Aarhus C',
  address_slug: 'fribovej-5-8000-aarhus-c',
  property_id: 100_000_003,
  property_type: 'house',
  weighted_area: 118,
  postal_code: '8000',
  city: 'Aarhus C',
  predicted_total_purchase_sum: 3_200_000,
  loans: [],
} as const satisfies HousingPayload
