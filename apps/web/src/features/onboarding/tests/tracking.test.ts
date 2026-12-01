import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { captureEvent } from '~/lib/analytics/posthog-client'

import { BLANK_CONTACT } from '../lib/contact'
import { ONBOARDING_ERROR, OnboardingRequestError } from '../lib/errors'
import {
  economicCheckTracking,
  stepViewTracking,
  trackAddressFound,
  trackContactGiven,
  trackOtpFailed,
  trackOtpResent,
  trackOtpSent,
  trackStepLeft,
} from '../lib/tracking'
import { useOnboardingStore } from '../onboarding.store'
import { savedHome } from './saved-home'

vi.mock('~/lib/analytics/posthog-client', () => ({ captureEvent: vi.fn() }))

const contact = {
  ...BLANK_CONTACT,
  firstName: ' Ane ',
  lastName: 'Hansen',
  email: 'ane@example.dk',
  phone: '20 30 40 50',
}

let marketing = true

const captured = () => vi.mocked(captureEvent).mock.calls
const pushes = () => window.dataLayer as Record<string, unknown>[]

beforeEach(() => {
  vi.mocked(captureEvent).mockClear()
  marketing = true
  vi.stubGlobal('window', {
    dataLayer: [],
    location: { hostname: 'app.finobo.dk' },
    CookieInformation: { getConsentGivenFor: () => marketing },
  })
  useOnboardingStore.getState().reset()
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('trackStepLeft', () => {
  it('sends the PostHog step and form_page_submitted, and beskriv_ditlaan when leaving the debt step', () => {
    trackStepLeft('/onboarding/debt', useOnboardingStore.getState())

    expect(captured()).toEqual([
      ['calculator_step_completed', expect.objectContaining({ step: '2debt_completed' })],
    ])
    expect(pushes()).toEqual([
      expect.objectContaining({
        event: 'form_page_submitted',
        step: '2debt_completed',
        page_number: 2,
      }),
      expect.objectContaining({ event: 'beskriv_ditlaan_laaneberegner' }),
    ])
  })

  it('sends the economy group to PostHog only', () => {
    trackStepLeft('/onboarding/expenses', useOnboardingStore.getState())

    expect(captured().map(([, payload]) => payload?.step)).toEqual([
      '2eco_expenses_completed',
      '2eco_completed',
    ])
    expect(pushes().map((push) => push.step)).toEqual(['2eco_expenses_completed'])
  })

  it('sends nothing for a page with no step event', () => {
    trackStepLeft('/onboarding/result', useOnboardingStore.getState())

    expect(captured()).toEqual([])
    expect(pushes()).toEqual([])
  })
})

describe('stepViewTracking', () => {
  const steps = () => captured().map(([, payload]) => payload?.step)

  it('sends the landing view first, then each showing of a step once', () => {
    const viewed = stepViewTracking()
    viewed('/onboarding/address')
    viewed('/onboarding/purpose')
    // A re-render or React's second effect in development is the same showing.
    viewed('/onboarding/purpose')
    viewed('/onboarding/debt')
    viewed('/onboarding/purpose')

    expect(steps()).toEqual(['0_landing_view', '2purpose_view', '2debt_view', '2purpose_view'])
    expect(captured()[0]).toEqual([
      'calculator_step_completed',
      {
        step: '0_landing_view',
        step_number: 0,
        step_outcome: 'view',
        step_category: 'landing',
        step_group: 'landing',
      },
    ])
  })

  it('sends a landing view per visit, from whichever step it opens on', () => {
    stepViewTracking()('/onboarding/contact')
    stepViewTracking()('/onboarding/contact')

    expect(steps()).toEqual([
      '0_landing_view',
      '3a_contact_view',
      '0_landing_view',
      '3a_contact_view',
    ])
  })

  it.each([
    ['/onboarding/debt', { step: '2debt_view', step_category: 'debt', step_group: 'debt' }],
    [
      '/onboarding/income',
      { step: '2eco_income_view', step_category: 'situation', step_group: 'economy' },
    ],
    [
      '/onboarding/contact',
      { step: '3a_contact_view', step_number: 3, step_category: 'contact', step_group: 'contact' },
    ],
  ] as const)("sends v4's view payload for %s", (to, expected) => {
    stepViewTracking()(to)

    const [, payload] = captured()[1] ?? []
    expect(payload).toMatchObject({ step_outcome: 'view', ...expected })
    expect(payload).not.toHaveProperty('step_screen')
  })

  it('sends the result without an outcome, as v4 does', () => {
    stepViewTracking()('/onboarding/result')

    expect(captured()[1]).toEqual([
      'calculator_step_completed',
      { step: '4c_result', step_number: 4, step_category: 'result', step_group: 'result' },
    ])
  })

  it('sends no view for the address step or the economic check', () => {
    const viewed = stepViewTracking()
    viewed('/onboarding/address')
    viewed('/onboarding/economic-check')

    expect(steps()).toEqual(['0_landing_view'])
  })
})

describe('the contact and address moments', () => {
  it.each([
    [
      trackAddressFound,
      {
        step: '1a_address_selected',
        step_number: 1,
        step_outcome: 'selected',
        step_category: 'address',
        step_group: 'address',
      },
    ],
    [
      () => trackContactGiven(contact),
      {
        step: '3a_contact_completed',
        step_number: 3,
        step_outcome: 'completed',
        step_category: 'contact',
        step_group: 'contact',
      },
    ],
    [
      trackOtpSent,
      {
        step: '3b_otp_sent',
        step_number: 3,
        step_outcome: 'sent',
        step_category: 'otp',
        step_group: 'otp_send',
      },
    ],
  ])("sends v4's step %#", (track, payload) => {
    track()

    expect(captured()).toEqual([['calculator_step_completed', payload]])
  })
})

describe('trackContactGiven', () => {
  it('sends the trimmed name and email, and leaves out the phone not yet given', () => {
    trackContactGiven({ ...contact, phone: '' })

    expect(pushes()[0]).toMatchObject({
      event: 'kontaktinfo_laaneberegner',
      user_data: { em: 'ane@example.dk', fn: 'Ane', ln: 'Hansen', country: 'DK' },
      first_name: 'Ane',
    })
    expect(pushes()[0]).not.toHaveProperty('phone_number')
    expect(pushes()[0]?.user_data).not.toHaveProperty('ph')
  })

  it('sends no personal data, and clears any earlier copy, without marketing consent', () => {
    marketing = false

    trackContactGiven(contact)

    expect(pushes()[0]).toEqual({
      event: 'kontaktinfo_laaneberegner',
      event_id: expect.any(String),
      user_data: null,
      email: null,
      phone_number: null,
      first_name: null,
      last_name: null,
      city: null,
      zip: null,
      country: null,
    })
  })
})

describe('trackOtpFailed', () => {
  it.each([
    [
      'contact',
      new OnboardingRequestError(ONBOARDING_ERROR.INVALID_VERIFICATION_CODE),
      'wrong_code',
      'calculator_otp_failed',
    ],
    [
      'contact',
      new OnboardingRequestError(ONBOARDING_ERROR.RATE_LIMITED),
      'rate_limit',
      'calculator_otp_failed',
    ],
    [
      'contact',
      new OnboardingRequestError(ONBOARDING_ERROR.SERVICE_UNAVAILABLE),
      'network',
      'calculator_otp_failed',
    ],
    ['contact', new TypeError('Failed to fetch'), 'network', 'calculator_otp_failed'],
    [
      'renew',
      new OnboardingRequestError(ONBOARDING_ERROR.INVALID_VERIFICATION_CODE),
      'wrong_code',
      'calculator_otp_renew_failed',
    ],
    [
      'renew',
      new OnboardingRequestError(ONBOARDING_ERROR.RATE_LIMITED),
      'rate_limit',
      'calculator_otp_renew_failed',
    ],
    [
      'renew',
      new OnboardingRequestError(ONBOARDING_ERROR.SERVICE_UNAVAILABLE),
      'network',
      'calculator_otp_renew_failed',
    ],
    ['renew', new TypeError('Failed to fetch'), 'network', 'calculator_otp_renew_failed'],
  ] as const)('reports a %s failure (%s) as %s on %s', (mode, error, reason, event) => {
    trackOtpFailed(error, mode)

    expect(captured()).toEqual([[event, { reason }]])
  })
})

describe('trackOtpResent', () => {
  it.each([
    ['contact', 'calculator_otp_resent'],
    ['renew', 'calculator_otp_renew_resent'],
  ] as const)('counts a %s resend on %s', (mode, event) => {
    trackOtpResent(2, mode)

    expect(captured()).toEqual([[event, { send_count: 2 }]])
  })
})

describe('economicCheckTracking', () => {
  let clock = 0
  const now = () => clock
  const answered = () => ({ ...useOnboardingStore.getState(), contact, home: savedHome })

  beforeEach(() => {
    clock = 1_000
  })

  it('sends the view once', () => {
    const events = economicCheckTracking(now)
    events.view()
    events.view()
    expect(captured()).toEqual([['calculator_economic_check_viewed']])
  })

  it('sends a decline as the lead to GTM only, with the contact and the home', () => {
    economicCheckTracking(now).answer(answered(), 'declined')

    // The API captures the answer for PostHog (D199).
    expect(captured()).toEqual([])
    const [finished, lead] = pushes()
    expect(finished).toMatchObject({
      event: 'boligberegner_gennemført',
      user_data: { em: 'ane@example.dk', ph: '+4520304050', fn: 'Ane', ln: 'Hansen' },
    })
    expect(finished?.user_data).not.toHaveProperty('ct')
    expect(lead).toMatchObject({
      event: 'lead_gf',
      accepted_economic_check: false,
      user_data: { ct: 'København N', zp: '2200', ph: '+4520304050' },
      city: 'København N',
      zip: '2200',
    })
    expect(lead?.event_id).not.toBe(finished?.event_id)
  })

  it('sends one answer for a double tap, and no abandon after it', () => {
    const events = economicCheckTracking(now)
    events.view()
    events.answer(answered(), 'accepted')
    events.answer(answered(), 'accepted')
    events.leave('unmount')

    expect(captured().slice(1)).toEqual([])
    expect(pushes().map((push) => push.event)).toEqual(['boligberegner_gennemført', 'lead_gf'])
  })

  it('sends one abandon with the dwell time when the step is left unanswered', () => {
    const events = economicCheckTracking(now)
    events.view()
    clock = 4_500
    events.leave('visibility')
    events.leave('unmount')
    expect(captured().slice(1)).toEqual([
      ['calculator_economic_check_abandoned', { dwellMs: 3_500, reason: 'visibility' }],
    ])
  })

  it('still sends an answer given after the tab came back', () => {
    const events = economicCheckTracking(now)
    events.view()
    events.leave('visibility')
    events.answer(answered(), 'accepted')
    expect(captured().map(([event]) => event)).toEqual([
      'calculator_economic_check_viewed',
      'calculator_economic_check_abandoned',
    ])
    expect(pushes().map((push) => push.event)).toEqual(['boligberegner_gennemført', 'lead_gf'])
  })

  it('sends no abandon before the view', () => {
    economicCheckTracking(now).leave('unmount')
    expect(captured()).toEqual([])
  })
})
