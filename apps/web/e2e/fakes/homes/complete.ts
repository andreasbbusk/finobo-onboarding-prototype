import { BANKS } from '../../stack/settings.ts'

import type { HousingPayload } from './index.ts'

/** Every field the mapper reads, two loans and no repayment type (the register has none). Invented address: a real one would put a household's loans in the repo. */
export const COMPLETE = {
  address: 'Testvej 12, 8000 Aarhus C',
  address_slug: 'testvej-12-8000-aarhus-c',
  property_id: 100_000_001,
  property_type: 'house',
  weighted_area: 142,
  postal_code: '8000',
  city: 'Aarhus C',
  latest_property_valuation: 3_400_000,
  latest_valuation_year: 2024.0,
  building_construction_year: 1979.0,
  current_purchase_date: '2016-05-01T00:00:00',
  current_purchase_price: 2_650_000,
  current_transfer_type: 'free_sale',
  predicted_total_purchase_sum: 4_100_000,
  loans: [
    {
      loan_type: 'Realkredit lån',
      principal_balance: 1_850_000,
      interest_rate: 1.0,
      contribution_rate: 0.75,
      remaining_loan_term: 22.5,
      loan_variant: 'Fastforrentet',
      lender: 'Totalkredit',
    },
    {
      loan_type: 'Bank lån',
      principal_balance: 240_000,
      interest_rate: 5.25,
      contribution_rate: 0,
      remaining_loan_term: 8,
      loan_variant: 'Variabelt',
      lender: 'DANSKE BANK A/S',
      lender_vat: Number(BANKS[0].value),
    },
  ],
} as const satisfies HousingPayload
