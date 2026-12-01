import {
  type Consent,
  type UpdatePersonResponse,
  getConsents as fetchConsents,
  getPerson as fetchPerson,
  updateConsent as saveConsent,
  updatePerson as savePerson,
} from '@finobo/api-contracts/generated/client'
import {
  ConsentType as ConsentTypeSchema,
  UpdateConsentRequest,
} from '@finobo/api-contracts/generated/zod'
import { updatePersonRequestSchema } from '@finobo/api-contracts/overlays'
import { ApiError } from '@finobo/api-contracts/client'
import type { ApiErrorCode } from '@finobo/api-contracts/shared'
import { createServerFn } from '@tanstack/react-start'
import { z } from 'zod'

import { type ActionResult, mapApiError } from '~/lib/api/action-result'
import { verifySession } from '~/lib/auth/verify-session'

import { PROFILE_ERROR, type ProfileErrorCode } from './lib/errors'

const PROFILE_API_ERRORS: Partial<Record<ApiErrorCode | 'error', ProfileErrorCode>> = {
  not_found: PROFILE_ERROR.COMPLETE_SIGNUP,
  unauthorized: PROFILE_ERROR.SESSION_EXPIRED,
}

function toProfileError(error: unknown): ActionResult<never, ProfileErrorCode> {
  if (!(error instanceof ApiError)) throw error
  return { data: null, error: mapApiError(error, PROFILE_ERROR.GENERIC, PROFILE_API_ERRORS) }
}

export const getPerson = createServerFn({ method: 'GET' }).handler(async () => {
  await verifySession()
  return fetchPerson()
})

export const updatePerson = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => updatePersonRequestSchema.parse(raw))
  .handler(async ({ data }): Promise<ActionResult<UpdatePersonResponse, ProfileErrorCode>> => {
    await verifySession()
    try {
      const person = await savePerson(data)
      return { data: person, error: null }
    } catch (error) {
      return toProfileError(error)
    }
  })

export const getConsents = createServerFn({ method: 'GET' }).handler(async () => {
  await verifySession()
  return fetchConsents()
})

const updateConsentInputSchema = z.object({
  consentType: ConsentTypeSchema,
  data: z.unknown(),
})

export const updateConsent = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => updateConsentInputSchema.parse(raw))
  .handler(async ({ data: input }): Promise<ActionResult<Consent, ProfileErrorCode>> => {
    await verifySession()
    const body = UpdateConsentRequest.parse(input.data)
    try {
      const consent = await saveConsent(input.consentType, body)
      return { data: consent, error: null }
    } catch (error) {
      return toProfileError(error)
    }
  })
