import {
  acceptEconomicCheck as recordEconomicCheck,
  bookMeeting as requestBooking,
  getMeetingSlots as fetchMeetingSlots,
  type BookMeetingResponse,
  type GetMeetingSlotsResponse,
  enrichAddress as fetchEnrichedAddress,
  estimateFixedExpenses as fetchFixedExpensesEstimate,
  type EstimateFixedExpensesResponse,
  type ListBanksResponse,
  listBanks as fetchBanks,
  calculateRefinancing,
  type CalculateRefinancingResponse,
  type SearchAddressResponse,
  searchAddress as fetchAddressSuggestions,
  sendOtp as requestOtp,
  submitLead as recordLead,
  verifyOtp as submitOtp,
} from '@finobo/api-contracts/generated/client'
import {
  AcceptEconomicCheckRequest,
  BookMeetingRequest,
  GetMeetingSlotsQueryParams,
  EnrichAddressRequest,
  EstimateFixedExpensesRequest,
  CalculateRefinancingRequest,
  SearchAddressQueryParams,
  SendOtpRequest,
  SubmitLeadRequest,
  VerifyOtpRequest,
} from '@finobo/api-contracts/generated/zod'
import type { ApiErrorCode } from '@finobo/api-contracts/shared'
import { createServerFn } from '@tanstack/react-start'

import {
  mapApiError,
  type ActionResult as ActionResultFor,
  type MutationResult,
} from '~/lib/api/action-result'
import { setOtpChallengeCookie, setPhoneVerifiedCookie } from '~/lib/auth/onboarding-proof'

import { ONBOARDING_ERROR, type OnboardingErrorCode } from './lib/errors'

type ActionResult<T> = ActionResultFor<T, OnboardingErrorCode>

type ApiErrorTable = Partial<Record<ApiErrorCode | 'error', OnboardingErrorCode>>

const ONBOARDING_API_ERRORS: ApiErrorTable = {
  too_many_requests: ONBOARDING_ERROR.RATE_LIMITED,
  bad_gateway: ONBOARDING_ERROR.SERVICE_UNAVAILABLE,
}

export function toActionError(
  error: unknown,
  fallback: OnboardingErrorCode,
  overrides?: ApiErrorTable,
): ActionResult<never> {
  return {
    data: null,
    error: mapApiError(error, fallback, { ...ONBOARDING_API_ERRORS, ...overrides }),
  }
}

export const searchAddress = createServerFn({ method: 'GET' })
  .validator((raw: unknown) => SearchAddressQueryParams.parse(raw))
  .handler(async ({ data }): Promise<ActionResult<SearchAddressResponse>> => {
    try {
      const result = await fetchAddressSuggestions({ query: data.query.trim() })
      return { data: result, error: null }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.SEARCH_ADDRESS)
    }
  })

export const listBanks = createServerFn({ method: 'GET' }).handler(
  async (): Promise<ActionResult<ListBanksResponse>> => {
    try {
      return { data: await fetchBanks(), error: null }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.LIST_BANKS)
    }
  },
)

export const estimateFixedExpenses = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => EstimateFixedExpensesRequest.parse(raw))
  .handler(async ({ data }): Promise<ActionResult<EstimateFixedExpensesResponse>> => {
    try {
      return { data: await fetchFixedExpensesEstimate(data), error: null }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.ESTIMATE_FIXED_EXPENSES)
    }
  })

type Json = string | number | boolean | null | Json[] | { [key: string]: Json }

function toJsonRecord(value: Record<string, unknown>): { [key: string]: Json } {
  // JSON round-trip is JSON by construction; Start rejects `Record<string, unknown>`.
  return JSON.parse(JSON.stringify(value)) as { [key: string]: Json }
}

export const enrichAddress = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => EnrichAddressRequest.parse(raw))
  .handler(async ({ data: body }) => {
    try {
      const result = await fetchEnrichedAddress(body)
      const { enrichmentData, ...property } = result.property
      return {
        data: {
          property: {
            ...property,
            ...(enrichmentData ? { enrichmentData: toJsonRecord(enrichmentData) } : {}),
          },
          registeredLoans: result.registeredLoans,
          suggestedBank: result.suggestedBank,
        },
        error: null,
      }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.ENRICH_ADDRESS)
    }
  })

// The challenge token stays in the httpOnly cookie, so the browser gets only the expiry.
export const sendOtp = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => SendOtpRequest.parse(raw))
  .handler(async ({ data: body }): Promise<ActionResult<{ expiresInSeconds: number }>> => {
    try {
      const result = await requestOtp(body)
      setOtpChallengeCookie(result.challengeToken, result.expiresInSeconds)
      return { data: { expiresInSeconds: result.expiresInSeconds }, error: null }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.SEND_OTP)
    }
  })

/** The API answers a wrong, expired or missing code alike with a 400. */
export const VERIFY_OTP_API_ERRORS: ApiErrorTable = {
  bad_request: ONBOARDING_ERROR.INVALID_VERIFICATION_CODE,
}

export const verifyOtp = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => VerifyOtpRequest.parse(raw))
  .handler(
    async ({ data: body }): Promise<ActionResult<{ verified: true; expiresInSeconds: number }>> => {
      try {
        const result = await submitOtp(body)
        setPhoneVerifiedCookie(result.phoneVerifiedToken, result.expiresInSeconds)
        return { data: { verified: true, expiresInSeconds: result.expiresInSeconds }, error: null }
      } catch (error) {
        return toActionError(error, ONBOARDING_ERROR.VERIFY_OTP, VERIFY_OTP_API_ERRORS)
      }
    },
  )

export const calculateSavings = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => CalculateRefinancingRequest.parse(raw))
  .handler(async ({ data: body }): Promise<ActionResult<CalculateRefinancingResponse>> => {
    try {
      return { data: await calculateRefinancing(body), error: null }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.CALCULATE_SAVINGS)
    }
  })

export const acceptEconomicCheck = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => AcceptEconomicCheckRequest.parse(raw))
  .handler(async ({ data: body }): Promise<MutationResult<OnboardingErrorCode>> => {
    try {
      await recordEconomicCheck(body)
      return { error: null }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.ACCEPT_ECONOMIC_CHECK)
    }
  })

// Best effort, so the code is a fallback the contact step never shows.
export const submitInitialLead = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => SubmitLeadRequest.parse(raw))
  .handler(async ({ data: body }): Promise<MutationResult<OnboardingErrorCode>> => {
    try {
      await recordLead(body)
      return { error: null }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.GENERIC)
    }
  })

export const getMeetingSlots = createServerFn({ method: 'GET' })
  .validator((raw: unknown) => GetMeetingSlotsQueryParams.parse(raw))
  .handler(async ({ data }): Promise<ActionResult<GetMeetingSlotsResponse>> => {
    try {
      return { data: await fetchMeetingSlots(data), error: null }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.MEETING_SLOTS)
    }
  })

/**
 * `conflict` asks for another time. `in_progress` and `not_confirmed` leave the meeting possibly
 * booked, and so does `error`: the transport throws it when its 20 s timeout ends the wait first
 * (PLAT-611), and for any answer without an error envelope, where the outcome is just as unknown.
 * After those, the API answers `conflict` for every overlapping time until the meeting is known, so
 * the result page reads a later `conflict` as still unknown (`mayBeBooked` in `lib/booking.ts`).
 */
export const BOOK_MEETING_API_ERRORS: ApiErrorTable = {
  // The booking is the call that sends the lead to verify again, so only it reads a 403 as a lost proof (the API cannot say expired from forged).
  forbidden: ONBOARDING_ERROR.PHONE_PROOF_REQUIRED,
  conflict: ONBOARDING_ERROR.SLOT_TAKEN,
  in_progress: ONBOARDING_ERROR.BOOKING_IN_PROGRESS,
  not_confirmed: ONBOARDING_ERROR.BOOKING_NOT_CONFIRMED,
  error: ONBOARDING_ERROR.BOOKING_NOT_CONFIRMED,
}

// The API reads the phone from the phone-verified proof cookie, which the transport forwards.
export const bookMeeting = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => BookMeetingRequest.parse(raw))
  .handler(async ({ data: body }): Promise<ActionResult<BookMeetingResponse>> => {
    try {
      return { data: await requestBooking(body), error: null }
    } catch (error) {
      return toActionError(error, ONBOARDING_ERROR.BOOK_MEETING, BOOK_MEETING_API_ERRORS)
    }
  })
