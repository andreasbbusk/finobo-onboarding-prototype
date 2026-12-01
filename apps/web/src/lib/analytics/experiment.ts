/** The PostHog Experiment flag v4's server splits traffic on (PLAT-549). */
export const PLATFORM_ONBOARDING_FLAG = 'platform-onboarding'

// v4's redirect adds these two to the landing URL. Renaming one breaks the split silently.
const DISTINCT_ID_PARAM = 'ph_distinct_id'
const VARIANT_PARAM = 'ph_variant'

// PostHog caps a distinct id at 200 characters; a variant key is a short slug.
const DISTINCT_ID_PATTERN = /^\S{1,200}$/
const VARIANT_PATTERN = /^[\w-]{1,64}$/

export interface RedirectAssignment {
  distinctId: string
  variant: string
}

// Memory only: nothing is stored before statistics consent, so a reload before consent drops it.
let assignment: RedirectAssignment | undefined

/**
 * Keeps the distinct id and variant v4's redirect passed, so PostHog can start with them once
 * statistics consent is given. Returns the URL without the two params, or null when it carried
 * neither.
 */
export function takeRedirectAssignment(href: string): URL | null {
  const url = new URL(href)
  const distinctId = url.searchParams.get(DISTINCT_ID_PARAM)
  const variant = url.searchParams.get(VARIANT_PARAM)
  if (distinctId === null && variant === null) return null

  if (
    distinctId &&
    variant &&
    DISTINCT_ID_PATTERN.test(distinctId) &&
    VARIANT_PATTERN.test(variant)
  ) {
    assignment ??= { distinctId, variant }
  }
  url.searchParams.delete(DISTINCT_ID_PARAM)
  url.searchParams.delete(VARIANT_PARAM)
  return url
}

/** The assignment this page load arrived with, or undefined for a visit that did not come through v4. */
export function redirectAssignment(): RedirectAssignment | undefined {
  return assignment
}
