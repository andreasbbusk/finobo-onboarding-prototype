import { isRedirect } from '@tanstack/react-router'
import { beforeEach, describe, expect, it } from 'vitest'

import { ONBOARDING_STEPS, requireStepPrerequisites, resolveOnboardingStep } from '../lib/steps'
import { useOnboardingStore } from '../onboarding.store'
import { completeMortgage, completeProperty, savedHome } from './saved-home'

const contactStep = ONBOARDING_STEPS.find((step) => step.to === '/onboarding/contact')!

function redirectTarget(pathname: string) {
  try {
    requireStepPrerequisites(pathname)
  } catch (error) {
    if (isRedirect(error)) return error.options.to
    throw error
  }
  return undefined
}

function settle(pathname: string) {
  let at = pathname
  for (let hop = 0; hop <= ONBOARDING_STEPS.length; hop++) {
    const to = redirectTarget(at)
    if (!to) return at
    at = to
  }
  return 'redirect loop'
}

describe('resolveOnboardingStep', () => {
  it('treats a trailing slash as the same step', () => {
    expect(resolveOnboardingStep('/onboarding/purpose/')?.step.to).toBe('/onboarding/purpose')
  })

  it('counts contact as the last of seven steps', () => {
    expect(resolveOnboardingStep('/onboarding/contact')?.progress).toEqual({ current: 7, total: 7 })
  })

  it('shows the expenses page as the same step as the income page', () => {
    expect(resolveOnboardingStep('/onboarding/expenses')?.progress).toEqual(
      resolveOnboardingStep('/onboarding/income')?.progress,
    )
  })

  it('shows the uncounted economic check as past the last step, with no way back', () => {
    const resolved = resolveOnboardingStep('/onboarding/economic-check')
    expect(resolved?.progress).toEqual({ current: 8, total: 7 })
    expect(resolved?.previous).toBeUndefined()
  })
})

describe('requireStepPrerequisites', () => {
  it.each([
    ['no home is saved', null],
    [
      'the property is incomplete',
      { ...savedHome, property: { ...completeProperty, squareMeters: null } },
    ],
  ])('sends a later step back to the address when %s', (_, home) => {
    useOnboardingStore.getState().setHome(home)
    expect(redirectTarget('/onboarding/purpose')).toBe('/onboarding/address')
  })

  it('guards the debt step behind the address too', () => {
    useOnboardingStore.getState().setHome(null)
    expect(redirectTarget('/onboarding/debt')).toBe('/onboarding/address')
    useOnboardingStore.getState().setHome(savedHome)
    expect(redirectTarget('/onboarding/debt')).toBeUndefined()
  })

  it('opens a later step once the address is complete', () => {
    useOnboardingStore.getState().setHome(savedHome)
    expect(redirectTarget('/onboarding/purpose')).toBeUndefined()
  })

  it('counts contact as done only for the number the code proved, while the proof lives', () => {
    const state = useOnboardingStore.getState()
    const proof = {
      status: 'verified',
      phone: '+4520304050',
      expiresAt: Date.now() + 60_000,
    } as const
    state.patchContact({ phone: '20 30 40 50' })
    state.setPhoneProof(proof)
    expect(contactStep.isComplete(useOnboardingStore.getState())).toBe(true)
    state.setPhoneProof({ ...proof, expiresAt: Date.now() - 1 })
    expect(contactStep.isComplete(useOnboardingStore.getState())).toBe(false)
    state.setPhoneProof(proof)
    state.patchContact({ phone: '20304051' })
    expect(contactStep.isComplete(useOnboardingStore.getState())).toBe(false)
  })
})

describe('the lock after contact', () => {
  const verified = { status: 'verified', phone: '+4520304050' } as const

  beforeEach(() => {
    const state = useOnboardingStore.getState()
    state.reset()
    state.setHome(savedHome)
    state.addLoan(completeMortgage)
    state.setFixedExpenses(27_000)
    state.patchContact({ phone: '20 30 40 50' })
  })

  it.each(['/onboarding/address', '/onboarding/debt', '/onboarding/contact'])(
    'sends %s on to the economic check while the number is verified',
    (pathname) => {
      useOnboardingStore.getState().setPhoneProof({ ...verified, expiresAt: Date.now() + 60_000 })
      expect(redirectTarget(pathname)).toBe('/onboarding/economic-check')
    },
  )

  it('opens the economic check while the number is verified', () => {
    useOnboardingStore.getState().setPhoneProof({ ...verified, expiresAt: Date.now() + 60_000 })
    expect(redirectTarget('/onboarding/economic-check')).toBeUndefined()
  })

  it('lifts once the proof expires, and sends the economic check back to contact', () => {
    useOnboardingStore.getState().setPhoneProof({ ...verified, expiresAt: Date.now() - 1 })
    expect(redirectTarget('/onboarding/debt')).toBeUndefined()
    expect(redirectTarget('/onboarding/economic-check')).toBe('/onboarding/contact')
  })

  it.each([
    ['expired', { ...verified, expiresAt: Date.now() - 1 }],
    ['cleared', { status: 'none' as const }],
    [
      'replaced by a new code',
      { ...verified, status: 'sent' as const, expiresAt: Date.now() + 60_000 },
    ],
  ])(
    'keeps the result open once the economic check is answered and the proof is %s',
    (_, proof) => {
      const state = useOnboardingStore.getState()
      state.setPhoneProof(proof)
      state.setEconomicCheck('declined')
      expect(redirectTarget('/onboarding/result')).toBeUndefined()
    },
  )

  it.each(['/onboarding/debt', '/onboarding/contact', '/onboarding/economic-check'])(
    'sends %s on to the result once the economic check is answered, even after the proof expires',
    (pathname) => {
      const state = useOnboardingStore.getState()
      state.setPhoneProof({ ...verified, expiresAt: Date.now() - 1 })
      state.setEconomicCheck('accepted')
      expect(redirectTarget(pathname)).toBe('/onboarding/result')
    },
  )

  it('keeps the economic check behind contact before any code is sent', () => {
    expect(redirectTarget('/onboarding/economic-check')).toBe('/onboarding/contact')
  })

  it.each(ONBOARDING_STEPS.map((step) => step.to))(
    'settles %s on the missing step instead of bouncing, when a verified number sits on an incomplete address',
    (pathname) => {
      const state = useOnboardingStore.getState()
      state.setPhoneProof({ ...verified, expiresAt: Date.now() + 60_000 })
      state.setHome(null)
      expect(settle(pathname)).toBe('/onboarding/address')
    },
  )
})
