import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { AnalyticsEvent } from '~/lib/analytics/events'
import { captureEvent } from '~/lib/analytics/posthog-client'

import { settleEntry, useStepChange } from '../hooks/use-step-change'
import { resolveOnboardingStep } from '../lib/steps'

// The hook runs as a plain function: no DOM here, and the order of its calls is all this tests.
const order: string[] = []
const navigate = vi.fn(async () => {
  order.push('navigate')
})
const setState = vi.fn()

vi.mock('react', async (actual) => ({
  ...(await actual<typeof import('react')>()),
  useEffect: () => {},
  useMemo: <T>(create: () => T) => create(),
  useRef: <T>(current: T) => ({ current }),
  useState: <T>(initial: T) => [initial, setState],
}))
vi.mock('@tanstack/react-router', () => ({
  useNavigate: () => navigate,
  useCanGoBack: () => true,
  useRouter: () => ({
    loadRouteChunk: async () => {},
    routesByPath: {},
    state: { location: { pathname: '/onboarding/purpose' } },
    subscribe: () => () => {},
    history: { back: () => {} },
  }),
}))
vi.mock('motion/react', () => ({ animate: async () => {} }))
vi.mock('@finobo/ui', () => ({ enter: {}, softExit: {} }))
vi.mock('~/lib/analytics/posthog-client', () => ({
  captureEvent: vi.fn((event: string) => order.push(event)),
}))

beforeEach(() => {
  order.length = 0
  vi.stubGlobal('window', {
    dataLayer: [],
    location: { hostname: 'app.finobo.dk' },
    CookieInformation: { getConsentGivenFor: () => false },
    matchMedia: () => ({ matches: false }),
  })
  vi.stubGlobal('document', { querySelector: () => null })
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('useStepChange', () => {
  // The next step sends its view as it mounts, so a leave sent after navigating lands behind it
  // and ordered funnels drop the visitor (PLAT-1084).
  it('sends the step-left event before navigating to the next step', async () => {
    const resolved = resolveOnboardingStep('/onboarding/purpose')
    if (!resolved) throw new Error('purpose is an onboarding step')
    const { goNext } = useStepChange(resolved, { current: {} as HTMLDivElement })

    goNext?.()
    await vi.waitFor(() => expect(navigate).toHaveBeenCalled())

    expect(vi.mocked(captureEvent)).toHaveBeenCalledWith(
      AnalyticsEvent.CALCULATOR_STEP_COMPLETED,
      expect.objectContaining({ step: '2purpose_completed' }),
    )
    expect(order).toEqual([AnalyticsEvent.CALCULATOR_STEP_COMPLETED, 'navigate'])
  })

  it('marks the step it goes to so that step enters the way the user went', async () => {
    const resolved = resolveOnboardingStep('/onboarding/purpose')
    if (!resolved?.previous) throw new Error('purpose has a step before it')
    const { goBack, entry } = useStepChange(resolved, { current: {} as HTMLDivElement })
    // The first step shown rises in as if continued to.
    expect(entry).toBe('forward')

    goBack?.()
    await vi.waitFor(() =>
      expect(setState).toHaveBeenCalledWith({
        to: resolved.previous?.to,
        direction: 'back',
        arrived: false,
      }),
    )
  })
})

describe('settleEntry', () => {
  const continued = { to: '/onboarding/bank', direction: 'forward', arrived: false } as const

  it('keeps the entry while the step it was set on still shows', () => {
    expect(settleEntry(continued, '/onboarding/debt')).toBe(continued)
  })

  it('marks the entry arrived as its step shows, so that step enters the way the user went', () => {
    expect(settleEntry(continued, '/onboarding/bank')).toEqual({ ...continued, arrived: true })
  })

  it("drops the entry once another step shows, so the browser's own back finds none", () => {
    expect(settleEntry({ ...continued, arrived: true }, '/onboarding/debt')).toBeNull()
  })
})
