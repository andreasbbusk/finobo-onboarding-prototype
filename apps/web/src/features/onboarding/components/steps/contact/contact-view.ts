import type { QueryClient } from '@tanstack/react-query'
import { redirect } from '@tanstack/react-router'
import { z } from 'zod'

import { toCalculatorRequest } from '../../../lib/calculation'
import {
  type ContactDraft,
  expiresAt,
  isCodePending,
  isPhoneVerified,
  nameGaps,
  type PhoneProof,
  toLead,
} from '../../../lib/contact'
import { ONBOARDING_ERROR, OnboardingRequestError } from '../../../lib/errors'
import {
  confirmCode,
  initialLead,
  meetingSlotsQuery,
  savingsQuery,
  sendInitialLead,
} from '../../../onboarding.queries'
import { useOnboardingStore } from '../../../onboarding.store'

export const contactSearchSchema = z.object({
  view: z.enum(['phone', 'code']).optional().catch(undefined),
})

type ContactSearch = z.infer<typeof contactSearchSchema>

export type ContactView = 'name' | NonNullable<ContactSearch['view']>

export function contactSearch(view: ContactView): ContactSearch {
  return view === 'name' ? {} : { view }
}

/** The view asked for, or the earliest one whose prerequisites are still missing. */
export function resolveContactView(
  requested: ContactSearch['view'],
  contact: ContactDraft,
  proof: PhoneProof,
): ContactView {
  if (requested === undefined || nameGaps(contact).length > 0) return 'name'
  if (requested === 'code' && (isCodePending(contact, proof) || isPhoneVerified(contact, proof))) {
    return 'code'
  }
  return 'phone'
}

/** Rewrites the URL to the view that can open, so the URL always names the view on screen. */
export function requireContactView({ view }: ContactSearch) {
  const { contact, phoneProof } = useOnboardingStore.getState()
  const allowed = resolveContactView(view, contact, phoneProof)
  if (allowed !== (view ?? 'name')) {
    throw redirect({ to: '/onboarding/contact', search: contactSearch(allowed), replace: true })
  }
}

// A wrong code is fixed by editing a digit, and a lock by waiting; anything else, such as a dropped connection, is worth sending again.
const NOT_RETRYABLE = new Set<string>([
  ONBOARDING_ERROR.INVALID_VERIFICATION_CODE,
  ONBOARDING_ERROR.RATE_LIMITED,
])

/** Whether a failed code check is worth sending again unchanged. */
export function canRetry(error: Error) {
  return !(error instanceof OnboardingRequestError && NOT_RETRYABLE.has(error.code))
}

/**
 * Checks the code for `phone`, then fetches the savings figure the next step opens with. `onCalculating`
 * brackets the fetch, so the view can say it is calculating rather than checking.
 */
export async function verifyCode(
  code: string,
  phone: string,
  queryClient: QueryClient,
  onCalculating: (calculating: boolean) => void,
) {
  const answers = useOnboardingStore.getState()
  const { contact, attribution, setPhoneProof } = answers
  // The verify writes only the phone, so a lead whose first call failed still needs name and consent.
  await sendInitialLead(initialLead(contact, attribution))
  const { expiresInSeconds } = await confirmCode({
    code,
    lead: toLead(contact, attribution),
  })
  // Saved before the calculation: the server has used the code, so a refresh from here must open past this view.
  setPhoneProof({ status: 'verified', phone, expiresAt: expiresAt(expiresInSeconds) })
  // Not awaited and errors swallowed: the result's calendar renders from cache, and BookingCard shows its own failure.
  // A month with no times left opens the calendar on the next, so that one loads too.
  void queryClient
    .fetchQuery(meetingSlotsQuery(0))
    .then(async (first) => {
      if (first.slots.length === 0) await queryClient.prefetchQuery(meetingSlotsQuery(1))
    })
    .catch(() => null)
  // After the code, since the calculator answers only a verified phone. A failed calculation does not block:
  // the result leads to the call without one.
  const request = toCalculatorRequest(answers)
  if (!request) return
  onCalculating(true)
  await queryClient
    .fetchQuery(savingsQuery(request))
    .catch(() => null)
    .finally(() => onCalculating(false))
}

/** The code only renews the proof: the lead and the calculation are already in. */
export async function renewProof(code: string, phone: string) {
  const { expiresInSeconds } = await confirmCode({ code })
  useOnboardingStore
    .getState()
    .setPhoneProof({ status: 'verified', phone, expiresAt: expiresAt(expiresInSeconds) })
}
