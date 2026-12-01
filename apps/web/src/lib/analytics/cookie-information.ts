/**
 * Cookie Information consent, read from the banner GTM injects (the app renders none).
 * Ported from v4 `client/src/platform/consent/cookieInformation.ts`.
 */

import { APP_HOST_ENVIRONMENTS } from './app-hosts'

/** Undefined from Cookie Information means the visitor has not chosen yet, not a refusal. */
export type StatisticsDecision = 'granted' | 'denied' | 'undecided'

declare global {
  interface Window {
    CookieInformation?: {
      getConsentGivenFor: (category: string) => unknown
    }
  }
}

// shortcut: read once per page load, so a full reload drops the override; persist it if testers need that.
let stagingOverrides: URLSearchParams | undefined

/**
 * Staging sits behind the VPN, where Cookie Information cannot reach it, so the banner never
 * answers. There statistics counts as granted unless the landing URL carries
 * `?consent_statistics=false`. Marketing stays denied unless it carries `?consent_marketing=true`,
 * since staging loads the production GTM container and a granted lead's personal data reaches it.
 * Read once, so it outlives the routes that strip the query string.
 */
function stagingConsent(category: 'statistics' | 'marketing'): boolean | undefined {
  if (APP_HOST_ENVIRONMENTS[window.location.hostname] !== 'staging') return undefined
  stagingOverrides ??= new URLSearchParams(window.location.search)
  const value = stagingOverrides.get(`consent_${category}`)
  return category === 'statistics' ? value !== 'false' : value === 'true'
}

/** Statistics consent gates PostHog. Missing API or no answer is undecided. */
export function readStatisticsDecision(): StatisticsDecision {
  const answer =
    stagingConsent('statistics') ??
    window.CookieInformation?.getConsentGivenFor('cookie_cat_statistic')
  if (answer === undefined) return 'undecided'
  return answer === true ? 'granted' : 'denied'
}

/** Marketing consent gates the personal data sent to GTM and the ad platforms. Only a yes counts. */
export function hasMarketingConsent(): boolean {
  return (
    stagingConsent('marketing') ??
    window.CookieInformation?.getConsentGivenFor('cookie_cat_marketing') === true
  )
}

/** Cookie Information fires this on page load and on every later choice. */
export function onConsentChanged(listener: () => void): void {
  window.addEventListener('CookieInformationConsentGiven', listener)
}
