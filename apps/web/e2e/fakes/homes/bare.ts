import type { HousingPayload } from './index.ts'

/** No property type, area or value signal, so the customer fills in all three. No loans. Invented address. */
export const BARE = {
  address: 'Ukendtvej 3, 8200 Aarhus N',
  address_slug: 'ukendtvej-3-8200-aarhus-n',
  property_id: 100_000_002,
  postal_code: '8200',
  city: 'Aarhus N',
} as const satisfies HousingPayload
