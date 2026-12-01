import { normalizeDanishPhone } from '@finobo/api-contracts/shared'

import { AnalyticsEvent } from '~/lib/analytics/events'
import { GtmEvent, type GtmUserData, pushGtmEvent } from '~/lib/analytics/gtm'
import { captureEvent } from '~/lib/analytics/posthog-client'

import type { EconomicCheck, OnboardingData } from '../onboarding.store'
import { type ContactDraft, trimmedName } from './contact'
import { ONBOARDING_ERROR, OnboardingRequestError } from './errors'
import {
  ADDRESS_SELECTED,
  CONTACT_COMPLETED,
  LANDING_VIEWED,
  OTP_SENT,
  type StepCompleted,
  stepCompletedPayloads,
  stepViewedPayload,
} from './step-events'
import type { OnboardingRoutePath } from './steps'

// Onboarding's measured moments. Each sends what PostHog and GTM need, so components name the moment, never a vendor.

type LeaveReason = 'unmount' | 'pagehide' | 'visibility'

/** Which answer to the economic check led to the booking card. */
export type BookingPlacement = 'result_yes' | 'result_no'

function contactUserData(contact: ContactDraft): GtmUserData {
  const phone = contact.phone.trim()
  return { ...trimmedName(contact), phone: phone && normalizeDanishPhone(phone) }
}

/** The API answers a wrong, expired or missing code alike, so all three are `wrong_code`. */
function otpFailedReason(error: unknown): 'wrong_code' | 'rate_limit' | 'network' {
  if (!(error instanceof OnboardingRequestError)) return 'network'
  if (error.code === ONBOARDING_ERROR.INVALID_VERIFICATION_CODE) return 'wrong_code'
  return error.code === ONBOARDING_ERROR.RATE_LIMITED ? 'rate_limit' : 'network'
}

function captureStep(payload: StepCompleted) {
  captureEvent(AnalyticsEvent.CALCULATOR_STEP_COMPLETED, payload)
}

/** A picked address whose lookup came back, before the visitor confirms it. */
export function trackAddressFound() {
  captureStep(ADDRESS_SELECTED)
  pushGtmEvent(GtmEvent.FIND_ADDRESS)
}

/**
 * One visit to the flow: each showing of a step sends its view once, and the first also sends the
 * landing view, as v4 does once per page load. A repeat of the step on screen is the same showing,
 * such as React running an effect twice in development.
 */
export function stepViewTracking() {
  let shown: OnboardingRoutePath | undefined
  return (to: OnboardingRoutePath) => {
    if (to === shown) return
    if (shown === undefined) captureStep(LANDING_VIEWED)
    shown = to
    const payload = stepViewedPayload(to)
    if (payload) captureStep(payload)
  }
}

/** Leaving a step with Continue. The economy screens also send their group's id, to PostHog only. */
export function trackStepLeft(to: OnboardingRoutePath, state: OnboardingData) {
  const payloads = stepCompletedPayloads(to, state)
  for (const payload of payloads) captureStep(payload)
  const [screen] = payloads
  if (screen)
    pushGtmEvent(GtmEvent.FORM_PAGE_SUBMITTED, {
      step: screen.step,
      page_number: screen.step_number,
    })
  if (to === '/onboarding/debt') pushGtmEvent(GtmEvent.DEBT_DESCRIBED)
}

export function trackContactGiven(contact: ContactDraft) {
  captureStep(CONTACT_COMPLETED)
  pushGtmEvent(GtmEvent.CONTACT_SUBMITTED, { userData: contactUserData(contact) })
}

/** Contact step, or the booking card renewing a proof that has lapsed. */
export type OtpMode = 'contact' | 'renew'

// A renewal is a second proof for a booking, so it must not count as the contact step's OTP.
const OTP_EVENT = {
  contact: {
    failed: AnalyticsEvent.CALCULATOR_OTP_FAILED,
    resent: AnalyticsEvent.CALCULATOR_OTP_RESENT,
  },
  renew: {
    failed: AnalyticsEvent.CALCULATOR_OTP_RENEW_FAILED,
    resent: AnalyticsEvent.CALCULATOR_OTP_RENEW_RESENT,
  },
} as const

/** The contact step's first code, not a resend or a renewal. */
export function trackOtpSent() {
  captureStep(OTP_SENT)
}

/** `sendCount` includes the first code, sent before the code view opened. */
export function trackOtpResent(sendCount: number, mode: OtpMode) {
  captureEvent(OTP_EVENT[mode].resent, { send_count: sendCount })
}

export function trackOtpFailed(error: unknown, mode: OtpMode) {
  captureEvent(OTP_EVENT[mode].failed, { reason: otpFailedReason(error) })
}

export function trackCalendarViewed(placement: BookingPlacement) {
  captureEvent(AnalyticsEvent.CALENDAR_VIEWED, { placement })
}

// PostHog gets the answer from the API (D199); GTM's lead stays here, since the ad pixels run in the browser.
function trackCheckAnswered(state: OnboardingData, answer: NonNullable<EconomicCheck>) {
  const accepted = answer === 'accepted'
  // Either answer completes the lead (D194).
  const contact = contactUserData(state.contact)
  const address = state.home?.address
  pushGtmEvent(GtmEvent.FORM_FINISHED, { userData: contact })
  pushGtmEvent(GtmEvent.LEAD, {
    accepted_economic_check: accepted,
    userData: { ...contact, city: address?.city, zip: address?.zipCode.toString() },
  })
}

/** One showing of the economic check: viewed once, answered once, and abandoned once if left unanswered. */
export function economicCheckTracking(now = Date.now) {
  let shownAt: number | undefined
  let answered = false
  let abandoned = false
  return {
    view() {
      if (shownAt !== undefined) return
      shownAt = now()
      captureEvent(AnalyticsEvent.CALCULATOR_ECONOMIC_CHECK_VIEWED)
    },
    // The answer buttons stay live while the step fades out, so a second tap must not count twice.
    answer(state: OnboardingData, answer: NonNullable<EconomicCheck>) {
      if (answered) return
      answered = true
      trackCheckAnswered(state, answer)
    },
    // A hidden tab counts as leaving, and an answer after the user comes back is still sent.
    leave(reason: LeaveReason) {
      if (shownAt === undefined || answered || abandoned) return
      abandoned = true
      captureEvent(AnalyticsEvent.CALCULATOR_ECONOMIC_CHECK_ABANDONED, {
        dwellMs: now() - shownAt,
        reason,
      })
    },
  }
}
