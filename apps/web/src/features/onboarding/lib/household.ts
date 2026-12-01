import {
  HouseholdSizeInput,
  householdSizeInputAdultsMax,
  householdSizeInputChildrenMax,
  householdSizeInputChildrenMin,
} from '@finobo/api-contracts/generated/zod'
import type { z } from 'zod'

/** The contract's caps. Paper's "12 Husstand" shows 1 adult and 0 children as the starting point. */
export const HOUSEHOLD_LIMITS = {
  adults: { min: HouseholdSizeInput.shape.adults.minValue ?? 1, max: householdSizeInputAdultsMax },
  children: { min: householdSizeInputChildrenMin, max: householdSizeInputChildrenMax },
} as const

export const householdSchema = HouseholdSizeInput

export type Household = z.infer<typeof householdSchema>

export const BLANK_HOUSEHOLD: Household = { adults: 1, children: 0 }

const clamp = (count: number, { min, max }: { min: number; max: number }) =>
  Math.min(max, Math.max(min, count))

/** Holds both counts inside the limits, so a count the schema would drop on restore is never saved. */
export function clampHousehold({ adults, children }: Household): Household {
  return {
    adults: clamp(adults, HOUSEHOLD_LIMITS.adults),
    children: clamp(children, HOUSEHOLD_LIMITS.children),
  }
}
