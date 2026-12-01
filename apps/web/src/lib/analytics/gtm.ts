import type { AnyRouter } from '@tanstack/react-router'

import { APP_HOST_ENVIRONMENTS } from './app-hosts'
import { hasMarketingConsent } from './cookie-information'

// The trigger names container GTM-PKRGFPB5 listens for. A renamed one stops its tags without an error.
export const GtmEvent = {
  PAGE_VIEW: 'page_view',
  FIND_ADDRESS: 'find_address',
  DEBT_DESCRIBED: 'beskriv_ditlaan_laaneberegner',
  CONTACT_SUBMITTED: 'kontaktinfo_laaneberegner',
  FORM_PAGE_SUBMITTED: 'form_page_submitted',
  FORM_FINISHED: 'boligberegner_gennemført',
  LEAD: 'lead_gf',
} as const

type GtmEventName = (typeof GtmEvent)[keyof typeof GtmEvent]

export interface GtmUserData {
  email?: string
  phone?: string
  firstName?: string
  lastName?: string
  city?: string
  zip?: string
}

type DataLayerEvent = Record<string, unknown> & { event: GtmEventName }

declare global {
  interface Window {
    dataLayer?: unknown[]
  }
}

const GTM_ID = 'GTM-PKRGFPB5'
// The container is served through the Stape custom domain, not googletagmanager.com.
const GTM_ORIGIN = 'https://etskrrwe.finobo.dk'
// GTM's own host allowlist decides which tags fire; this list only keeps the container off localhost and previews.
const GTM_HOSTS = Object.keys(APP_HOST_ENVIRONMENTS)

// Denied until the Cookie Information tag inside GTM updates it, so Google tags never read a missing state as granted.
const CONSENT_DEFAULTS = {
  ad_storage: 'denied',
  ad_user_data: 'denied',
  ad_personalization: 'denied',
  analytics_storage: 'denied',
  functionality_storage: 'granted',
  personalization_storage: 'denied',
  security_storage: 'granted',
  wait_for_update: 500,
}

export const gtmNoscriptSrc = `${GTM_ORIGIN}/ns.html?id=${GTM_ID}`

// Runs in <head> before hydration: the consent default has to reach the dataLayer before the container loads.
export const gtmBootstrapScript = `(function () {
  window.dataLayer = window.dataLayer || [];
  function gtag() { window.dataLayer.push(arguments); }
  gtag('consent', 'default', ${JSON.stringify(CONSENT_DEFAULTS)});
  if (${JSON.stringify(GTM_HOSTS)}.indexOf(window.location.hostname) === -1) return;
  window.dataLayer.push({ 'gtm.start': new Date().getTime(), event: 'gtm.js' });
  var script = document.createElement('script');
  script.async = true;
  script.src = '${GTM_ORIGIN}/gtm.js?id=${GTM_ID}';
  document.head.appendChild(script);
})();`

function pushDataLayer(event: DataLayerEvent): void {
  ;(window.dataLayer ??= []).push(event)
}

function withoutBlanks(fields: Record<string, string | undefined>) {
  return Object.fromEntries(Object.entries(fields).filter(([, value]) => value))
}

// GTM's tags read Meta's advanced-matching keys from user_data and the same values from flat keys; they hash before sending.
function userDataFields({ email, phone, firstName, lastName, city, zip }: GtmUserData) {
  const country = 'DK'
  return {
    user_data: withoutBlanks({
      em: email,
      ph: phone,
      fn: firstName,
      ln: lastName,
      ct: city,
      zp: zip,
      country,
    }),
    ...withoutBlanks({
      email,
      phone_number: phone,
      first_name: firstName,
      last_name: lastName,
      city,
      zip,
      country,
    }),
  }
}

// GTM's data model keeps every key an earlier push set, so a push without consent nulls them or tags reuse them.
const CLEARED_USER_DATA = Object.fromEntries(
  ['user_data', 'email', 'phone_number', 'first_name', 'last_name', 'city', 'zip', 'country'].map(
    (key) => [key, null],
  ),
)

/**
 * Pushes a GTM trigger event. `userData` is plaintext, and every script on the page can read the dataLayer,
 * so it is left out, and any earlier copy cleared, without marketing consent.
 */
export function pushGtmEvent(
  event: GtmEventName,
  { userData, ...fields }: { userData?: GtmUserData } & Record<string, unknown> = {},
): void {
  pushDataLayer({
    ...fields,
    ...(hasMarketingConsent() ? userData && userDataFields(userData) : CLEARED_USER_DATA),
    event,
    // GTM's pixel tags dedupe on event_id, so every push gets its own.
    event_id: crypto.randomUUID(),
  })
}

function pushPageView(): void {
  pushGtmEvent(GtmEvent.PAGE_VIEW, {
    page_path: window.location.pathname,
    // No query string: some routes carry secrets in it, such as the household invite token.
    page_url: window.location.origin + window.location.pathname,
  })
}

/** Pushes `page_view` for the page the app mounted on and for every later path change. */
export function trackPageViews(router: AnyRouter): () => void {
  let lastPath: string | undefined
  // By path, not `pathChanged`: an `ssr: false` route's first client load reports a path change for the page already counted.
  const track = () => {
    if (window.location.pathname === lastPath) return
    lastPath = window.location.pathname
    pushPageView()
  }
  track()
  return router.subscribe('onResolved', track)
}
