import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { AnalyticsEvent } from '~/lib/analytics/events'
import { captureEvent } from '~/lib/analytics/posthog-client'

import { useStepChange } from '../hooks/use-step-change'
import { resolveOnboardingStep } from '../lib/steps'

// The hook runs as a plain function: no DOM here, and the order of its calls is all this tests.
const order: string[] = []
const navigate = vi.fn(async () => {
  order.push('navigate')
})

vi.mock('react', async (actual) => ({
  ...(await actual<typeof import('react')>()),
  useEffect: () => {},
  useMemo: <T>(create: () => T) => create(),
  useRef: <T>(current: T) => ({ current }),
}))
vi.mock('@tanstack/react-router', () => ({
  useNavigate: () => navigate,
  useCanGoBack: () => true,
  useRouter: () => ({
    loadRouteChunk: async () => {},
    routesByPath: {},
    state: { location: { pathname: '/onboarding/purpose' } },
  }),
}))
vi.mock('motion/react', () => ({ animate: async () => {} }))
vi.mock('@finobo/ui', () => ({ softExit: {} }))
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
})
