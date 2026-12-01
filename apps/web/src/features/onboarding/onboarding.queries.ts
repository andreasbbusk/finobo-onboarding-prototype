import type {
  AcceptEconomicCheckRequest,
  AddressSuggestion,
  Attribution,
  BookMeetingRequest,
  EstimateFixedExpensesRequest,
  EnrichAddressResponse,
  CalculateRefinancingResponse,
  CalculateRefinancingRequest,
  SubmitLeadRequest,
  VerifyOtpRequest,
} from '@finobo/api-contracts/generated/client'
import { AcceptedCalculation } from '@finobo/api-contracts/generated/zod'
import * as Sentry from '@sentry/react'
import { queryOptions, skipToken } from '@tanstack/react-query'
import { z } from 'zod'

import { readVisit, withAttributionCookies } from '~/lib/analytics/attribution'

import { CONTACT_CONSENTS, type ContactDraft, toLead } from './lib/contact'
import { ONBOARDING_ERROR, OnboardingRequestError } from './lib/errors'
import { useOnboardingStore } from './onboarding.store'
import {
  acceptEconomicCheck,
  bookMeeting,
  calculateSavings,
  enrichAddress,
  estimateFixedExpenses,
  getMeetingSlots,
  listBanks,
  searchAddress,
  sendOtp,
  submitInitialLead,
  verifyOtp,
} from './onboarding.functions'

export function addressSuggestionsQuery(term: string) {
  return queryOptions({
    queryKey: ['onboarding', 'address-suggestions', term],
    // A newer term cancels the query, and the signal aborts its request.
    queryFn: async ({ signal }) => {
      const result = await searchAddress({ data: { query: term }, signal })
      if (result.error) throw new OnboardingRequestError(result.error)
      return result.data.suggestions
    },
    retry: false,
  })
}

/** The list is fixed for a visit, so it is fetched once and filtered as the user types. */
export const banksQuery = queryOptions({
  queryKey: ['onboarding', 'banks'],
  queryFn: async () => {
    const result = await listBanks()
    if (result.error) throw new OnboardingRequestError(result.error)
    return result.data
  },
  staleTime: Infinity,
})

/** The same household gets the same estimate, so it is asked once per answer. */
export function fixedExpensesEstimateQuery(
  request: EstimateFixedExpensesRequest,
  enabled: boolean,
) {
  return queryOptions({
    enabled,
    queryKey: ['onboarding', 'fixed-expenses-estimate', request],
    queryFn: async () => {
      const result = await estimateFixedExpenses({ data: request })
      if (result.error) throw new OnboardingRequestError(result.error)
      return result.data.fixedMonthlyExpenses
    },
    staleTime: Infinity,
    // The field is locked while this loads, so a hung API locks it for one timeout, not two.
    retry: false,
  })
}

export const PROPERTY_TYPES = ['Villa', 'Ejerlejlighed', 'Rækkehus', 'Fritidsbolig'] as const

export type PropertyType = (typeof PROPERTY_TYPES)[number]

function isPropertyType(type: string | null): type is PropertyType {
  return PROPERTY_TYPES.some((known) => known === type)
}

export async function fetchProperty(suggestion: AddressSuggestion): Promise<EnrichAddressResponse> {
  const result = await enrichAddress({
    data: { slug: suggestion.id, displayLabel: suggestion.displayLabel },
  })
  if (result.error) throw new OnboardingRequestError(result.error)
  const { property } = result.data
  return {
    ...result.data,
    property: {
      ...property,
      propertyType: isPropertyType(property.propertyType) ? property.propertyType : null,
      squareMeters: property.squareMeters || null,
      estimatedValue: property.estimatedValue || null,
    },
  }
}

export async function sendCode(phone: string) {
  const result = await sendOtp({ data: { phone } })
  if (result.error) throw new OnboardingRequestError(result.error)
  return result.data
}

export async function confirmCode(request: VerifyOtpRequest) {
  const result = await verifyOtp({ data: request })
  if (result.error) throw new OnboardingRequestError(result.error)
  return result.data
}

/** What the initial lead carries, for both views that send it. */
export function initialLead(contact: ContactDraft, attribution: Attribution): SubmitLeadRequest {
  return { ...toLead(contact, withAttributionCookies(attribution)), visit: readVisit() }
}

/** A best-effort call that failed is reported, never shown: the user has already moved on. */
function reportFailure(error: unknown) {
  Sentry.captureException(error)
  return null
}

/**
 * Sends the initial lead unless these very answers were sent before. Marked sent before the call, so a
 * double click sends once; a failed call is forgotten, so returning with the same answers sends again.
 * A failed lead never reaches the user, who moves on at once; the code view sends it once more before
 * it verifies. Only this call carries the name and consent: the SMS verify writes just the phone.
 */
export async function sendInitialLead(lead: SubmitLeadRequest) {
  // Only the contact: the visit's page address and the attribution cookies (GA's session cookie on every
  // hit) differ between the views that send, so a key with them resends a lead that already went through.
  const sent = JSON.stringify(lead.contact)
  const store = useOnboardingStore.getState()
  if (store.sentLead === sent) return
  store.setSentLead(sent)
  const result = await submitInitialLead({ data: lead }).catch(reportFailure)
  // Only if no newer answers were sent meanwhile.
  if ((!result || result.error) && useOnboardingStore.getState().sentLead === sent) {
    useOnboardingStore.getState().setSentLead(null)
  }
}

/** The calculator's answer for the case so far. No request, no call: the step shows no figure. */
export function savingsQuery(request: CalculateRefinancingRequest | null) {
  const saved = useOnboardingStore.getState().calculation
  return queryOptions({
    queryKey: ['onboarding', 'savings', request],
    queryFn: request
      ? async () => {
          const result = await calculateSavings({ data: request })
          if (result.error) throw new OnboardingRequestError(result.error)
          useOnboardingStore.getState().setCalculation({ request, response: result.data })
          return result.data
        }
      : skipToken,
    // The same case gets the same answer, so a refresh reuses it instead of spending the rate limit.
    initialData:
      request && JSON.stringify(saved?.request) === JSON.stringify(request)
        ? saved?.response
        : undefined,
    staleTime: Infinity,
    retry: false,
    // A failed calculation stays failed until the case changes, so no later step meets a figure arriving late.
    retryOnMount: false,
  })
}

// AcceptedCalculation is strict, so a plain object over its shape drops the response's other fields.
const acceptedCalculation = z.object(AcceptedCalculation.shape)

/** Who answered comes from the contact step, as the calculation takes it; the figure only when one was shown. */
async function answerCheck(
  accepted: boolean,
  contact: ContactDraft,
  calculation: CalculateRefinancingResponse | undefined,
) {
  const result = await acceptEconomicCheck({
    data: {
      acceptedEconomicCheck: accepted,
      email: contact.email.trim(),
      consents: CONTACT_CONSENTS,
      result: calculation && acceptedCalculation.parse(calculation),
    } satisfies AcceptEconomicCheckRequest,
  })
  if (result.error) throw new OnboardingRequestError(result.error)
}

/**
 * A failed answer is reported, not shown: the user moves on to the result at once. Losing one costs
 * only the HubSpot field and the funnel event, which the API already treats as best-effort.
 */
export function sendCheckAnswer(
  accepted: boolean,
  contact: ContactDraft,
  calculation: CalculateRefinancingResponse | undefined,
) {
  return answerCheck(accepted, contact, calculation).catch(reportFailure)
}

/** One month of the meeting link's free times, `monthOffset` months from the current one. */
export function meetingSlotsQuery(monthOffset: number) {
  return queryOptions({
    queryKey: ['onboarding', 'meeting-slots', monthOffset],
    queryFn: async () => {
      const result = await getMeetingSlots({ data: { monthOffset } })
      if (result.error) throw new OnboardingRequestError(result.error)
      return result.data
    },
    // The API's read ends in 8 s, so only a hung API reaches the timeout, and a retry would double that wait.
    retry: false,
  })
}

export async function bookCall(request: BookMeetingRequest) {
  // A call that never answered may still have reached the API, so it counts as a possible booking.
  const result = await bookMeeting({ data: request }).catch(() => {
    throw new OnboardingRequestError(ONBOARDING_ERROR.BOOK_MEETING)
  })
  if (result.error) throw new OnboardingRequestError(result.error)
  return result.data
}
