import { BANKS } from '../../stack/settings.ts'

import type { HousingPayload } from './index.ts'

/** A complete property with one mortgage, unlike `complete`'s two loans, for a customer who changes address. Invented address. */
export const ONE_LOAN = {
  address: 'Flyttevej 8, 8000 Aarhus C',
  address_slug: 'flyttevej-8-8000-aarhus-c',
  property_id: 100_000_004,
  property_type: 'house',
  weighted_area: 131,
  postal_code: '8000',
  city: 'Aarhus C',
  predicted_total_purchase_sum: 3_750_000,
  loans: [
    {
      loan_type: 'Realkredit lån',
      principal_balance: 1_200_000,
      interest_rate: 2.0,
      contribution_rate: 0.5,
      remaining_loan_term: 25,
      loan_variant: 'Fastforrentet',
      lender: 'Nykredit',
      registration_submitter_vat: Number(BANKS[1].value),
    },
  ],
} as const satisfies HousingPayload
