import { QueryClient } from '@tanstack/react-query'
import { isRedirect } from '@tanstack/react-router'
import { describe, expect, it, vi } from 'vitest'

import { BLANK_CONTACT } from '../../../../lib/contact'
import { ONBOARDING_ERROR, OnboardingRequestError } from '../../../../lib/errors'
import { confirmCode, meetingSlotsQuery, sendInitialLead } from '../../../../onboarding.queries'
import { useOnboardingStore } from '../../../../onboarding.store'
import { savedHome } from '../../../../tests/saved-home'
import {
  canRetry,
  renewProof,
  requireContactView,
  resolveContactView,
  verifyCode,
} from '../contact-view'

vi.mock('../../../../onboarding.queries', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../../../onboarding.queries')>()),
  // The real one reads the visit from document.cookie, which node has not got.
  initialLead: vi.fn(),
  sendInitialLead: vi.fn(),
  confirmCode: vi.fn(),
}))

// The calculation's request is not under test; any request lets the fetch start.
vi.mock('../../../../lib/calculation', () => ({ toCalculatorRequest: () => ({}) }))

const named = {
  ...BLANK_CONTACT,
  firstName: ' Ane ',
  lastName: 'Jensen',
  email: 'ane@example.dk',
  consent: true,
  phone: '20 30 40 50',
}

const none = { status: 'none' } as const
const sent = { status: 'sent', phone: '+4520304050', expiresAt: Date.now() + 60_000 } as const

describe('resolveContactView', () => {
  it('opens on the name view', () => {
    expect(resolveContactView(undefined, named, none)).toBe('name')
  })

  it.each([
    ['a name is missing', { ...named, firstName: '  ' }],
    ['the email has no domain dot', { ...named, email: 'ane@example' }],
    ['consent is not given', { ...named, consent: false }],
  ])('keeps later views on the name view while %s', (_, contact) => {
    expect(resolveContactView('phone', contact, none)).toBe('name')
    expect(resolveContactView('code', contact, sent)).toBe('name')
  })

  it('opens the phone view once the name view is complete', () => {
    expect(resolveContactView('phone', named, none)).toBe('phone')
  })

  it('opens the code view while a code is pending for the number in the form', () => {
    expect(resolveContactView('code', named, sent)).toBe('code')
  })

  it('opens the code view for an expired code, so it can be resent', () => {
    expect(resolveContactView('code', named, { ...sent, expiresAt: Date.now() - 1 })).toBe('code')
  })

  it.each([
    ['no code was sent', none],
    ['the code went to another number', { ...sent, phone: '+4599887766' }],
  ] as const)('resolves the code view to the phone view when %s', (_, proof) => {
    expect(resolveContactView('code', named, proof)).toBe('phone')
  })

  it('resolves the code view to the phone view once the number in the form changes', () => {
    expect(resolveContactView('code', { ...named, phone: '20304051' }, sent)).toBe('phone')
  })
})

describe('requireContactView', () => {
  function redirectSearch(view: 'phone' | 'code' | undefined) {
    try {
      requireContactView({ view })
    } catch (error) {
      if (isRedirect(error)) return error.options.search
      throw error
    }
    return undefined
  }

  it('rewrites a view that cannot open to the one that can', () => {
    useOnboardingStore.getState().patchContact(named)
    useOnboardingStore.getState().setPhoneProof(none)
    expect(redirectSearch('code')).toEqual({ view: 'phone' })
    expect(redirectSearch('phone')).toBeUndefined()
  })
})

describe('canRetry', () => {
  it.each([
    ['a wrong code', ONBOARDING_ERROR.INVALID_VERIFICATION_CODE],
    ['a rate limit', ONBOARDING_ERROR.RATE_LIMITED],
  ])('does not offer a retry for %s', (_, code) => {
    expect(canRetry(new OnboardingRequestError(code))).toBe(false)
  })

  it.each([
    ['a failed check', new OnboardingRequestError(ONBOARDING_ERROR.VERIFY_OTP)],
    ['a dropped connection', new Error('Failed to fetch')],
  ])('offers a retry for %s', (_, error) => {
    expect(canRetry(error)).toBe(true)
  })
})

describe('verifyCode', () => {
  it('saves the verified proof before the calculation answers', async () => {
    useOnboardingStore.getState().reset()
    useOnboardingStore.getState().patchContact(named)
    useOnboardingStore.getState().setHome(savedHome)
    vi.mocked(sendInitialLead).mockResolvedValue(undefined)
    vi.mocked(confirmCode).mockResolvedValue({ verified: true, expiresInSeconds: 600 })
    let answerCalculation = () => {}
    const queryClient = new QueryClient()
    vi.spyOn(queryClient, 'fetchQuery').mockReturnValue(
      new Promise((resolve) => (answerCalculation = () => resolve(null))),
    )
    const calculating = vi.fn()

    const verified = verifyCode('123456', '+4520304050', queryClient, calculating)
    await vi.waitFor(() => expect(calculating).toHaveBeenLastCalledWith(true))
    expect(useOnboardingStore.getState().phoneProof).toMatchObject({
      status: 'verified',
      phone: '+4520304050',
    })

    answerCalculation()
    await verified
    expect(calculating).toHaveBeenLastCalledWith(false)
  })

  it.each([
    ['loads only the first month', [{ startsAt: '2026-11-24T08:00:00Z' }], [0]],
    ['loads the next month too when the first has no times left', [], [0, 1]],
  ])('%s of meeting times, without waiting for them', async (_, slots, months) => {
    useOnboardingStore.getState().reset()
    useOnboardingStore.getState().patchContact(named)
    useOnboardingStore.getState().setHome(savedHome)
    vi.mocked(sendInitialLead).mockResolvedValue(undefined)
    vi.mocked(confirmCode).mockResolvedValue({ verified: true, expiresInSeconds: 600 })
    const queryClient = new QueryClient()
    const fetch = vi
      .spyOn(queryClient, 'fetchQuery')
      .mockImplementation(({ queryKey }) =>
        Promise.resolve(queryKey[1] === 'meeting-slots' ? { slots } : null),
      )
    const prefetch = vi.spyOn(queryClient, 'prefetchQuery').mockReturnValue(new Promise(() => {}))

    await verifyCode('123456', '+4520304050', queryClient, vi.fn())

    const loaded = [...fetch.mock.calls, ...prefetch.mock.calls]
      .map(([options]) => options.queryKey)
      .filter((key) => key[1] === 'meeting-slots')
    expect(loaded).toEqual(months.map((month) => meetingSlotsQuery(month).queryKey))
  })
})

describe('renewProof', () => {
  it('confirms the code with no lead and stores a verified proof with the new expiry', async () => {
    useOnboardingStore.getState().reset()
    vi.mocked(confirmCode).mockClear().mockResolvedValue({ verified: true, expiresInSeconds: 600 })
    const before = Date.now()

    await renewProof('123456', '+4520304050')

    expect(confirmCode).toHaveBeenCalledWith({ code: '123456' })
    const proof = useOnboardingStore.getState().phoneProof
    expect(proof).toMatchObject({ status: 'verified', phone: '+4520304050' })
    expect(proof.status === 'verified' && proof.expiresAt).toBeGreaterThanOrEqual(before + 600_000)
  })
})
