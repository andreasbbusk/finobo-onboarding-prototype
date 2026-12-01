import type { ConsentType } from '@finobo/api-contracts/generated/client'

import { getConsents, getPerson, updateConsent, updatePerson } from './profile.functions'

export async function getPersonAction() {
  return getPerson()
}

export async function updatePersonAction(rawData: unknown) {
  return updatePerson({ data: rawData })
}

export async function getConsentsAction() {
  return getConsents()
}

export async function updateConsentAction(consentType: ConsentType, rawData: unknown) {
  return updateConsent({ data: { consentType, data: rawData } })
}
