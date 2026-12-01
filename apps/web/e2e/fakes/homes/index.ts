/** One hand-written Raadtilbolig home per address, which `v3/bolig/{slug}` answers and the autocomplete row derives from, so the two agree. */
import { BANKS } from '../../stack/settings.ts'

import { COMPLETE } from './complete.ts'
import { NO_LOANS } from './no-loans.ts'
import { LOOKUP_DOWN } from './lookup-down.ts'
import { BARE } from './bare.ts'
import { ONE_LOAN } from './one-loan.ts'

/** The `property` facts as `HousingPropertyV3.cs` reads them, and the loans on its property record as `HousingLoan.cs` does; a home missing a required field opens the address step with its address alone. */
export interface HousingPayload {
  address: string
  address_slug: string
  property_id: number
  property_type?: string
  weighted_area?: number
  postal_code?: string
  city?: string
  latest_property_valuation?: number
  latest_valuation_year?: number
  building_construction_year?: number
  current_purchase_date?: string
  current_purchase_price?: number
  current_transfer_type?: string
  predicted_total_purchase_sum?: number
  loans?: HousingLoanPayload[]
}

export interface HousingLoanPayload {
  loan_type?: string
  principal_balance?: number
  interest_rate?: number
  contribution_rate?: number
  remaining_loan_term?: number
  loan_variant?: string
  refinance_date?: string
  lender?: string
  lender_vat?: number
  registration_submitter_vat?: number
}

/** One address's answers. */
export interface Home extends HousingPayload {
  /** What `v3/bolig` answers instead of the payload; the address step then opens with the address alone. */
  housingStatus?: number
}

export const HOMES = {
  complete: COMPLETE,
  noLoans: NO_LOANS,
  lookupDown: LOOKUP_DOWN,
  bare: BARE,
  oneLoan: ONE_LOAN,
} as const satisfies Record<string, Home>

export type HomeName = keyof typeof HOMES

/** The bank a home's loans suggest. A home missing here leaves the ordinary picker. */
export const SUGGESTED_BANK = {
  complete: BANKS[0].name,
  oneLoan: BANKS[1].name,
} as const satisfies Partial<Record<HomeName, string>>

export function suggestedBank(home: HomeName): string | null {
  const suggestions: Partial<Record<HomeName, string>> = SUGGESTED_BANK
  return suggestions[home] ?? null
}
