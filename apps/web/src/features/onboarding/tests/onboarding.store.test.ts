import { beforeEach, describe, expect, it } from 'vitest'

import { BLANK_CONTACT } from '../lib/contact'
import { INCOME_RANGE } from '../lib/income'
import { BLANK_LOAN } from '../lib/loans'
import { ONBOARDING_STORAGE_KEY, useOnboardingStore } from '../onboarding.store'
import { calculation, savedHome as home } from './saved-home'

function store() {
  return useOnboardingStore.getState()
}

async function restore(state: object) {
  sessionStorage.setItem(ONBOARDING_STORAGE_KEY, JSON.stringify({ state, version: 0 }))
  await useOnboardingStore.persist.rehydrate()
}

describe('useOnboardingStore', () => {
  beforeEach(() => store().reset())

  it('saves the answers for the tab', () => {
    store().setAttribution({ utmSource: 'newsletter' })
    store().setHome(home)
    store().setPurposeOptions(['purchase', 'renovation'])
    expect(JSON.parse(sessionStorage.getItem(ONBOARDING_STORAGE_KEY) ?? '')).toMatchObject({
      state: {
        attribution: { utmSource: 'newsletter' },
        home,
        purpose: { options: ['renovation', 'purchase'], note: '' },
      },
    })
  })

  it('restores saved answers, with purposes in canonical order', async () => {
    await restore({
      attribution: { utmSource: 'newsletter' },
      home,
      purpose: { options: ['purchase', 'renovation'], note: 'elbil' },
    })
    expect(store()).toMatchObject({
      attribution: { utmSource: 'newsletter' },
      home,
      purpose: { options: ['renovation', 'purchase'], note: 'elbil' },
    })
  })

  it('restores the lookup suggestion without choosing the bank for the customer', async () => {
    const suggestedBank = { name: 'Nordea' }
    store().setHome({ ...home, suggestedBank })
    const persisted = JSON.parse(sessionStorage.getItem(ONBOARDING_STORAGE_KEY) ?? '')
    store().reset()
    await restore(persisted.state)
    expect(store().home?.suggestedBank).toEqual(suggestedBank)
    expect(store().bank).toBeNull()
  })

  it('drops an invalid suggestion while keeping the saved home', async () => {
    await restore({ home: { ...home, suggestedBank: { name: 42 } } })
    expect(store().home).toEqual(home)
  })

  it('cuts a restored note to the length the request accepts', async () => {
    await restore({ purpose: { options: ['move'], note: 'x'.repeat(2500) } })
    expect(store().purpose).toEqual({ options: ['move'], note: 'x'.repeat(2000) })
  })

  it('keeps the other answers when one no longer parses', async () => {
    await restore({ home, purpose: { options: ['renamed-option'], note: '' } })
    expect(store().home).toEqual(home)
    expect(store().purpose).toEqual({ options: [], note: '' })
  })

  it('restores loans, and drops a list that no longer parses', async () => {
    const loan = {
      ...BLANK_LOAN,
      id: '123e4567-e89b-42d3-a456-426614174000',
      kind: 'banklaan',
      remainingDebt: 50_000,
    }
    await restore({ loans: [loan] })
    expect(store().loans).toEqual([loan])
    store().reset()
    await restore({ home, loans: [{ ...loan, kind: 'leasing' }] })
    expect(store().home).toEqual(home)
    expect(store().loans).toEqual([])
  })

  it('keeps the adults at two however often one more is added', () => {
    for (let press = 0; press < 3; press++) {
      store().patchHousehold({ adults: store().household.adults + 1 })
    }
    expect(store().household).toEqual({ adults: 2, children: 0 })
  })

  it('restores the household, and drops counts outside the bounds', async () => {
    await restore({ household: { adults: 2, children: 3 } })
    expect(store().household).toEqual({ adults: 2, children: 3 })
    store().reset()
    await restore({ household: { adults: 3, children: 3 } })
    expect(store().household).toEqual({ adults: 1, children: 0 })
  })

  it('keeps the second salary through a change to one adult and back', () => {
    store().patchHousehold({ adults: 2 })
    store().patchIncome({ adult1: 38_000, adult2: 41_000 })
    store().patchHousehold({ adults: 1 })
    store().patchHousehold({ adults: 2 })
    expect(store().income).toEqual({ adult1: 38_000, adult2: 41_000 })
  })

  it('drops the saved expenses when the household or income they were set for changes', () => {
    store().setFixedExpenses(27_000)
    store().patchHousehold({ adults: 1 })
    expect(store().fixedExpenses).toBe(27_000)
    store().patchHousehold({ children: 3 })
    expect(store().fixedExpenses).toBeNull()
    store().setFixedExpenses(31_000)
    store().patchIncome({ adult1: 38_000 })
    expect(store().fixedExpenses).toBeNull()
  })

  it('restores the income, and drops a salary past the cap', async () => {
    await restore({ income: { adult1: 38_000, adult2: null } })
    expect(store().income).toEqual({ adult1: 38_000, adult2: null })
    store().reset()
    await restore({ home, income: { adult1: INCOME_RANGE.max + 1, adult2: null } })
    expect(store().home).toEqual(home)
    expect(store().income).toEqual({ adult1: null, adult2: null })
  })

  it('restores the fixed expenses, and drops a figure past the cap', async () => {
    await restore({ fixedExpenses: 27_000 })
    expect(store().fixedExpenses).toBe(27_000)
    store().reset()
    await restore({ home, fixedExpenses: 1_500_000 })
    expect(store().home).toEqual(home)
    expect(store().fixedExpenses).toBeNull()
  })

  it('saves the fixed expenses in a form that survives a reload', async () => {
    store().setFixedExpenses(27_500.4)
    await restore({ fixedExpenses: store().fixedExpenses })
    expect(store().fixedExpenses).toBe(27_500)
    store().setFixedExpenses(1_200_000)
    await restore({ fixedExpenses: store().fixedExpenses })
    expect(store().fixedExpenses).toBe(1_000_000)
  })

  it('restores the chosen bank, and drops one that is not text', async () => {
    await restore({ bank: 'Skjern Bank' })
    expect(store().bank).toBe('Skjern Bank')
    store().reset()
    await restore({ home, bank: 42 })
    expect(store().home).toEqual(home)
    expect(store().bank).toBeNull()
  })

  it('restores the contact details', async () => {
    const contact = { ...BLANK_CONTACT, firstName: 'Ane', phone: '20 30 40 50' }
    await restore({ contact })
    expect(store().contact).toEqual(contact)
  })

  it.each([
    { status: 'none' },
    { status: 'sent', phone: '+4520304050', expiresAt: 1_700_000_000_000 },
    { status: 'verified', phone: '+4520304050', expiresAt: 1_700_000_000_000 },
  ])('restores a $status phone proof', async (phoneProof) => {
    await restore({ phoneProof })
    expect(store().phoneProof).toEqual(phoneProof)
  })

  it('restores the economic check answer, and drops one it does not know', async () => {
    await restore({ economicCheck: 'declined' })
    expect(store().economicCheck).toBe('declined')
    await restore({ economicCheck: 'maybe' })
    expect(store().economicCheck).toBeNull()
  })

  it('restores a saved calculation, and drops one in a shape the contract no longer has', async () => {
    await restore({ calculation })
    expect(store().calculation).toEqual(calculation)
    await restore({ calculation: { ...calculation, response: { yearlySavings: 1 } } })
    expect(store().calculation).toBeNull()
  })

  it('restores a booked call, and drops one in a shape the contract no longer has', async () => {
    const booking = {
      booking: {
        outcome: 'booked',
        startsAt: '2026-11-02T09:00:00+01:00',
        endsAt: '2026-11-02T09:20:00+01:00',
        consultant: null,
      },
      timeZone: 'Europe/Copenhagen',
    }
    await restore({ booking })
    expect(store().booking).toEqual(booking)
    await restore({ booking: { ...booking, booking: { startsAt: 'tomorrow' } } })
    expect(store().booking).toBeNull()
  })

  it.each([
    ['an unknown status', { status: 'pending', phone: '+4520304050', expiresAt: 1 }],
    ['a number that is not E.164', { status: 'verified', phone: '20304050', expiresAt: 1 }],
    ['no expiry', { status: 'sent', phone: '+4520304050' }],
  ])('falls back to no proof for %s, keeping the other answers', async (_, phoneProof) => {
    await restore({ home, phoneProof })
    expect(store().home).toEqual(home)
    expect(store().phoneProof).toEqual({ status: 'none' })
  })
})
