import { beforeEach, describe, expect, it } from 'vitest'

import { stepCompletedPayloads } from '../lib/step-events'
import { ONBOARDING_STEPS } from '../lib/steps'
import { useOnboardingStore } from '../onboarding.store'
import { savedHome } from './saved-home'

const state = () => useOnboardingStore.getState()
const stepIds = (to: Parameters<typeof stepCompletedPayloads>[0]) =>
  stepCompletedPayloads(to, state()).map((payload) => payload.step)

describe('stepCompletedPayloads', () => {
  beforeEach(() => state().reset())

  it('sends events for every step before the economic check', () => {
    const sent = ONBOARDING_STEPS.filter((step) => stepCompletedPayloads(step.to, state()).length)
    expect(sent.map((step) => step.to)).toEqual([
      '/onboarding/address',
      '/onboarding/purpose',
      '/onboarding/debt',
      '/onboarding/bank',
      '/onboarding/household',
      '/onboarding/income',
      '/onboarding/expenses',
      '/onboarding/contact',
    ])
  })

  it('sends an economy screen with its screen and as the whole economy step', () => {
    state().patchIncome({ adult1: 40_000 })
    expect(stepCompletedPayloads('/onboarding/income', state())).toEqual([
      {
        step: '2eco_income_completed',
        step_number: 2,
        step_outcome: 'completed',
        step_category: 'situation',
        step_group: 'economy',
        step_screen: 'income',
      },
      {
        step: '2eco_completed',
        step_number: 2,
        step_outcome: 'completed',
        step_category: 'situation',
        step_group: 'economy',
      },
    ])
  })

  it('counts leaving without a bank or a complete income as a skip', () => {
    expect(stepIds('/onboarding/bank')).toEqual(['2bank_skipped'])
    expect(stepIds('/onboarding/income')).toEqual(['2eco_income_skipped', '2eco_skipped'])
  })

  it('counts a chosen bank as completed', () => {
    state().setBank('Nordea')
    expect(stepIds('/onboarding/bank')).toEqual(['2bank_completed'])
  })

  it("tells a confirmed suggestion from a bank of the customer's own", () => {
    const bank = () => stepCompletedPayloads('/onboarding/bank', state())[0]
    expect(bank()).toMatchObject({ bank_suggested: false })
    expect(bank()).not.toHaveProperty('bank_source')
    state().setHome({ ...savedHome, suggestedBank: { name: 'Nordea' } })
    expect(bank()).toMatchObject({ step: '2bank_skipped', bank_suggested: true })
    expect(bank()).not.toHaveProperty('bank_source')
    state().setBank('Nordea')
    expect(bank()).toMatchObject({ bank_suggested: true, bank_source: 'suggestion' })
    state().setBank('Danske Bank')
    expect(bank()).toMatchObject({ bank_suggested: true, bank_source: 'own' })
  })
})
