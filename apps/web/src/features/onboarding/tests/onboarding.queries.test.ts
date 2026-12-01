import * as Sentry from '@sentry/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { mayBeBooked } from '../lib/booking'
import { BLANK_CONTACT, toLead } from '../lib/contact'
import { ONBOARDING_ERROR } from '../lib/errors'
import {
  acceptEconomicCheck,
  bookMeeting,
  enrichAddress,
  submitInitialLead,
} from '../onboarding.functions'
import {
  bookCall,
  fetchProperty,
  sendCheckAnswer,
  savingsQuery,
  sendInitialLead,
} from '../onboarding.queries'
import { useOnboardingStore } from '../onboarding.store'
import { calculation, completeProperty, savedHome } from './saved-home'

vi.mock('@sentry/react', () => ({ captureException: vi.fn() }))

vi.mock('../onboarding.functions', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../onboarding.functions')>()),
  acceptEconomicCheck: vi.fn(),
  bookMeeting: vi.fn(),
  enrichAddress: vi.fn(),
  submitInitialLead: vi.fn(),
}))

describe('fetchProperty', () => {
  it.each([{ name: 'Nordea' }, null])(
    'passes on the backend suggestion %j',
    async (suggestedBank) => {
      vi.mocked(enrichAddress).mockResolvedValueOnce({
        data: { property: completeProperty, registeredLoans: [], suggestedBank },
        error: null,
      })
      const lookup = await fetchProperty(savedHome.address)
      expect(lookup.suggestedBank).toEqual(suggestedBank)
    },
  )
})

describe('savingsQuery', () => {
  beforeEach(() => useOnboardingStore.getState().reset())

  it('answers a refresh with the saved calculation for the same case', () => {
    useOnboardingStore.getState().setCalculation(calculation)
    const query = savingsQuery(structuredClone(calculation.request))
    expect(query.initialData).toEqual(calculation.response)
  })

  it('asks again once the case has changed', () => {
    useOnboardingStore.getState().setCalculation(calculation)
    const query = savingsQuery({ ...calculation.request, propertyValue: 3_000_000 })
    expect(query.initialData).toBeUndefined()
  })
})

describe('sendInitialLead', () => {
  const contact = {
    ...BLANK_CONTACT,
    firstName: ' Ane ',
    lastName: 'Hansen',
    email: 'ane@example.dk',
    consent: true,
  }
  const lead = toLead(contact, {})

  beforeEach(() => {
    useOnboardingStore.getState().reset()
    vi.mocked(submitInitialLead).mockReset().mockResolvedValue({ error: null })
  })

  it('sends the same answers once', async () => {
    await sendInitialLead(lead)
    await sendInitialLead(toLead({ ...contact }, {}))
    expect(submitInitialLead).toHaveBeenCalledTimes(1)
    expect(submitInitialLead).toHaveBeenCalledWith({ data: lead })
  })

  it('sends the same answers once from another page', async () => {
    const visit = { cookieConsentMarketing: true, cookieConsentStatistics: true }
    await sendInitialLead({
      ...lead,
      visit: { ...visit, pageLocation: 'https://finobo.dk/onboarding/contact' },
    })
    await sendInitialLead({
      ...lead,
      visit: { ...visit, pageLocation: 'https://finobo.dk/onboarding/contact?view=code' },
    })
    expect(submitInitialLead).toHaveBeenCalledTimes(1)
  })

  it('sends the same answers once when an attribution cookie changed', async () => {
    await sendInitialLead(toLead(contact, { gaSession: 'GS2.1.s1764100000$o1$g1$t1764100010' }))
    await sendInitialLead(toLead(contact, { gaSession: 'GS2.1.s1764100000$o1$g1$t1764100040' }))
    expect(submitInitialLead).toHaveBeenCalledTimes(1)
  })

  it('sends again when the email changes the payload', async () => {
    await sendInitialLead(lead)
    await sendInitialLead(toLead({ ...contact, email: 'ane@example.com' }, {}))
    expect(submitInitialLead).toHaveBeenCalledTimes(2)
  })

  it('sends again after a reset', async () => {
    await sendInitialLead(lead)
    useOnboardingStore.getState().reset()
    await sendInitialLead(lead)
    expect(submitInitialLead).toHaveBeenCalledTimes(2)
  })

  it.each([
    [
      'an error result',
      () => vi.mocked(submitInitialLead).mockResolvedValue({ error: ONBOARDING_ERROR.GENERIC }),
    ],
    ['a thrown error', () => vi.mocked(submitInitialLead).mockRejectedValue(new Error('offline'))],
  ])('never throws on %s, and sends the same answers again', async (_name, fail) => {
    fail()
    await expect(sendInitialLead(lead)).resolves.toBeUndefined()
    await sendInitialLead(lead)
    expect(submitInitialLead).toHaveBeenCalledTimes(2)
  })

  it('reports a call that threw, but not an error the API already answered', async () => {
    vi.mocked(Sentry.captureException).mockClear()
    vi.mocked(submitInitialLead).mockResolvedValueOnce({ error: ONBOARDING_ERROR.GENERIC })
    await sendInitialLead(lead)
    expect(Sentry.captureException).not.toHaveBeenCalled()

    vi.mocked(submitInitialLead).mockRejectedValueOnce(new Error('offline'))
    await sendInitialLead(lead)
    expect(Sentry.captureException).toHaveBeenCalledTimes(1)
  })

  it('sends once while the first call is still running', async () => {
    let finish: (result: { error: null }) => void = () => {}
    vi.mocked(submitInitialLead).mockReturnValue(new Promise((resolve) => (finish = resolve)))
    const first = sendInitialLead(lead)
    await sendInitialLead(lead)
    finish({ error: null })
    await first
    expect(submitInitialLead).toHaveBeenCalledTimes(1)
  })

  it('keeps newer answers marked when an older call fails late', async () => {
    const newer = toLead({ ...contact, email: 'ane@example.com' }, {})
    let fail: (reason: Error) => void = () => {}
    vi.mocked(submitInitialLead).mockReturnValueOnce(new Promise((_, reject) => (fail = reject)))
    const first = sendInitialLead(lead)
    await sendInitialLead(newer)
    fail(new Error('offline'))
    await first
    await sendInitialLead(newer)
    expect(submitInitialLead).toHaveBeenCalledTimes(2)
  })
})

describe('economic check answers', () => {
  const { request, response } = calculation
  const contact = { ...BLANK_CONTACT, email: ` ${request.email} ` }
  const answer = (acceptedEconomicCheck: boolean) => ({
    data: {
      acceptedEconomicCheck,
      email: request.email,
      consents: request.consents,
      result: expect.objectContaining({ monthlySavings: response.monthlySavings }),
    },
  })

  beforeEach(() => {
    vi.mocked(acceptEconomicCheck).mockReset().mockResolvedValue({ error: null })
    vi.mocked(Sentry.captureException).mockClear()
  })

  it.each([true, false])('sends %s with the email, consents and shown figure', async (accepted) => {
    await sendCheckAnswer(accepted, contact, response)
    expect(acceptEconomicCheck).toHaveBeenCalledWith(answer(accepted))
  })

  it('sends the answer without a figure when the calculation failed', async () => {
    await sendCheckAnswer(true, contact, undefined)
    expect(acceptEconomicCheck).toHaveBeenCalledWith({
      data: { acceptedEconomicCheck: true, email: request.email, consents: request.consents },
    })
  })

  it.each([
    [
      'an error result',
      () => vi.mocked(acceptEconomicCheck).mockResolvedValue({ error: ONBOARDING_ERROR.GENERIC }),
    ],
    [
      'a thrown error',
      () => vi.mocked(acceptEconomicCheck).mockRejectedValue(new Error('offline')),
    ],
  ])('never lets an answer fail on %s', async (_name, fail) => {
    fail()
    await expect(sendCheckAnswer(true, contact, response)).resolves.toBeNull()
    expect(Sentry.captureException).toHaveBeenCalledTimes(1)
  })
})

describe('bookCall', () => {
  it('treats a call that never answered as a possible booking', async () => {
    vi.mocked(bookMeeting).mockRejectedValue(new TypeError('Failed to fetch'))
    const error = await bookCall({} as never).catch((reason: unknown) => reason)
    expect(mayBeBooked(error)).toBe(true)
  })
})
