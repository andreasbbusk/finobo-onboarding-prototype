import { POSTHOG_DISTINCT_ID_HEADER, POSTHOG_SESSION_ID_HEADER } from '@finobo/api-contracts/shared'
import posthog from 'posthog-js'

import { clientEnv } from '~/lib/env'

import { APP_HOST_ENVIRONMENTS } from './app-hosts'
import type { AnalyticsEventName } from './events'

/** False when the project token is unset — every analytics call then no-ops. */
export const hasAnalytics = Boolean(clientEnv.VITE_POSTHOG_PROJECT_TOKEN)

type Action = () => void

// Until statistics consent is answered, calls wait here; `posthog-init` flushes or drops them.
let consent: 'undecided' | 'granted' | 'denied' = 'undecided'
let pending: Action[] = []

function whenConsented(action: Action): void {
  if (!hasAnalytics || consent === 'denied') return
  if (consent === 'granted') action()
  else pending.push(action)
}

/** Called by `posthog-init` once PostHog is initialised and opted in. */
export function startCapturing(): void {
  consent = 'granted'
  const queued = pending
  pending = []
  queued.forEach((action) => action())
}

/** Called by `posthog-init` on a decline: queued calls are dropped, later ones ignored. */
export function stopCapturing(): void {
  consent = 'denied'
  pending = []
}

/** The id the lead's HubSpot contact keeps. Undefined without statistics consent. */
export function analyticsDistinctId(): string | undefined {
  return consent === 'granted' ? posthog.get_distinct_id() : undefined
}

/**
 * The ids the API keys its events on and joins them to this session's replay. Every server-function call
 * sends them (`start.ts`); without statistics consent there are none, so the API captures nothing.
 */
export function analyticsHeaders(): Record<string, string> {
  if (consent !== 'granted') return {}
  return {
    [POSTHOG_DISTINCT_ID_HEADER]: posthog.get_distinct_id(),
    [POSTHOG_SESSION_ID_HEADER]: posthog.get_session_id(),
  }
}

/** Identify by the identity provider's account id; email is a person property only. */
export function identifyUser(userId: string, email?: string | null): void {
  whenConsented(() => posthog.identify(userId, email ? { email } : undefined))
}

// The first-touch campaign, kept here so init and every reset can register it again.
let campaign: Record<string, string> = {}

/**
 * Super properties: the environment, so production and beta traffic can be told apart in the
 * shared project, and the first-touch campaign. reset() clears super properties, so every reset
 * registers them again.
 */
export function registerSuperProperties(): void {
  posthog.register({ environment: APP_HOST_ENVIRONMENTS[window.location.hostname] ?? 'local' })
  registerCampaignForSession()
}

/** Registers the campaign now if PostHog is capturing; otherwise init or the next reset does. */
export function registerCampaign(properties: Record<string, string>): void {
  campaign = properties
  if (consent === 'granted') registerCampaignForSession()
}

// For the session only, as the onboarding store keeps it: a plain super property would tag every
// later visit in this browser with the first campaign, where v4 tags only the visit it came with.
function registerCampaignForSession() {
  if (Object.keys(campaign).length > 0) posthog.register_for_session(campaign)
}

export function resetAnalytics(): void {
  whenConsented(() => {
    posthog.reset()
    registerSuperProperties()
  })
}

export function captureEvent(
  event: AnalyticsEventName,
  properties?: Record<string, string | number | boolean | null | undefined>,
): void {
  // A queued event keeps the time it happened, not the time consent arrived.
  const timestamp = new Date()
  whenConsented(() => posthog.capture(event, properties, { timestamp }))
}
