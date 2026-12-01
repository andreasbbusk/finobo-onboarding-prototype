import type { EnrichedProperty } from '@finobo/api-contracts/generated/client'
import { describe, expect, it } from 'vitest'

import { addressAdvisor } from '../address-advisor'

const complete = {
  propertyType: 'Villa',
  squareMeters: 140,
  estimatedValue: 2_450_000,
} as EnrichedProperty
const partial = { ...complete, squareMeters: null }

describe('addressAdvisor', () => {
  it('greets before an address is shown', () => {
    expect(addressAdvisor({ foundShown: false, property: complete, lookupResult: complete })).toBe(
      'onboarding_advisor_address_greeting',
    )
  })

  it('says it is looking while the housing data loads', () => {
    expect(addressAdvisor({ foundShown: true, property: null, lookupResult: null })).toBe(
      'onboarding_advisor_address_loading',
    )
  })

  it('says it found everything when the lookup was complete', () => {
    expect(addressAdvisor({ foundShown: true, property: complete, lookupResult: complete })).toBe(
      'onboarding_advisor_address_found',
    )
  })

  it('asks for the rest when the lookup missed something, even after the user filled it in', () => {
    expect(addressAdvisor({ foundShown: true, property: complete, lookupResult: partial })).toBe(
      'onboarding_advisor_address_partial',
    )
  })
})
