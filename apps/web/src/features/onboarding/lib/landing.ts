import { redirect } from '@tanstack/react-router'

import { readLandingAttribution, registerFirstTouch } from '~/lib/analytics/attribution'
import { takeRedirectAssignment } from '~/lib/analytics/experiment'

import { useOnboardingStore } from '../onboarding.store'

/**
 * Keeps what the landing URL carries before the index redirect drops its query: the first-touch
 * campaign, and the experiment assignment v4's redirect adds. The assignment must reach neither
 * page_location nor the lead's landing page, so a URL carrying it is replaced without it.
 */
export function keepLanding(href: string): void {
  const withoutAssignment = takeRedirectAssignment(href)
  keepFirstTouch(withoutAssignment?.href ?? href)
  if (withoutAssignment) {
    const { pathname, search, hash } = withoutAssignment
    throw redirect({ href: pathname + search + hash, replace: true })
  }
}

// Registered on every load, not only when first kept, so a reset on a later page puts it back.
function keepFirstTouch(href: string) {
  const { attribution, setAttribution } = useOnboardingStore.getState()
  const landing = Object.keys(attribution).length > 0 ? attribution : readLandingAttribution(href)
  if (!landing) return
  if (landing !== attribution) setAttribution(landing)
  registerFirstTouch(landing)
}
