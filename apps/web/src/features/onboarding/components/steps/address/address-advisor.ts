import type { EnrichedProperty } from '@finobo/api-contracts/generated/client'

import * as m from '~/paraglide/messages.js'

import { isPropertyComplete } from '../../../lib/property'

interface AddressAdvisorInput {
  foundShown: boolean
  property: EnrichedProperty | null
  lookupResult: EnrichedProperty | null
}

export function addressAdvisor({ foundShown, property, lookupResult }: AddressAdvisorInput) {
  if (!foundShown) return m.onboarding_advisor_address_greeting()
  if (!property) return m.onboarding_advisor_address_loading()
  if (isPropertyComplete(lookupResult)) return m.onboarding_advisor_address_found()
  return m.onboarding_advisor_address_partial()
}
