import type { Home } from './index.ts'

/** Autocomplete finds it, then `v3/bolig` fails as if Raadtilbolig were down. Invented address. */
export const LOOKUP_DOWN = {
  address: 'Nedevej 1, 8000 Aarhus C',
  address_slug: 'nedevej-1-8000-aarhus-c',
  property_id: 100_000_005,
  housingStatus: 503,
} as const satisfies Home
