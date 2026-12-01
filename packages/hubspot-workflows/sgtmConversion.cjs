'use strict'

/**
 * HubSpot workflow custom code: send one guld / diamant / selvbook conversion to sGTM.
 *
 * There is one workflow per event, each cloned from the same setup. The workflow's
 * trigger decides the event; the only line that differs between the three copies is
 * EVENT_NAME below. The code never reads konverteringspunkt__c, which may have changed
 * during the delay. It sends the event if the visitor gave marketing consent.
 * See README.md for the triggers and the input mapping.
 *
 * require() must be top-level (HubSpot linter rejects require inside functions).
 * Do not paste module.exports.
 */

const axios = require('axios')

/** Set per workflow: "guld", "diamant" or "selvbook". */
const EVENT_NAME = 'guld'

const SGTM_URL = 'https://etskrrwe.finobo.dk/hs'
const REQUEST_TIMEOUT_MS = 6000
/** Two tries at 6 s plus the pause stay inside HubSpot's 20-second limit per run. */
const MAX_ATTEMPTS = 2
const RETRY_DELAY_MS = 500

const CONVERSIONS = ['guld', 'diamant', 'selvbook']

/** The v4 calculator and the platform app, each with its beta host. */
const CALCULATOR_HOST = /^(laaneberegner(-beta)?|app(\.beta)?)\.finobo\.dk$/

function trim(value) {
  if (value === undefined || value === null) return ''
  return String(value).trim()
}

function isTrue(value) {
  return trim(value).toLowerCase() === 'true'
}

function firstNonEmpty(...values) {
  for (const value of values) {
    if (trim(value)) return trim(value)
  }
  return ''
}

function omitEmpty(obj) {
  const out = {}
  for (const [key, value] of Object.entries(obj)) {
    if (value === undefined || value === null) continue
    if (typeof value === 'string' && value.trim() === '') continue
    out[key] = value
  }
  return out
}

function isCalculatorUrl(url) {
  try {
    return CALCULATOR_HOST.test(new URL(trim(url)).hostname)
  } catch {
    // Not a URL (empty or malformed): it can't point at the calculator.
    return false
  }
}

/** Ignores konverteringspunkt__c: it may have changed during the workflow's delay. */
function deriveLeadSource(input, eventName) {
  if (isCalculatorUrl(input.page_location)) return 'laaneberegner'
  if (eventName === 'selvbook') return 'hubspot_meetings'
  if (trim(input.hs_object_source_label).toUpperCase() === 'MEETINGS') return 'hubspot_meetings'
  return 'other'
}

function danishE164(raw) {
  const digits = trim(raw).replace(/\D/g, '')
  if (digits.length === 8) return `+45${digits}`
  if (digits.startsWith('45') && digits.length >= 10) return `+${digits}`
  if (trim(raw).startsWith('+') && digits.length >= 8) return `+${digits}`
  return ''
}

/** First of phone / mobilephone that gives a valid number. */
function toE164Phone(rawPhone, rawMobile) {
  return danishE164(rawPhone) || danishE164(rawMobile)
}

function buildUserData(input) {
  const country = trim(input.country) || 'DK'
  const address = omitEmpty({
    first_name: trim(input.firstname),
    last_name: trim(input.lastname),
    street: trim(input.address),
    city: trim(input.city),
    postal_code: trim(input.zip),
    country: /^(danmark|denmark)$/i.test(country) ? 'DK' : country,
  })
  const userData = omitEmpty({
    email_address: trim(input.email),
    phone_number: toE164Phone(input.phone, input.mobilephone),
  })
  if (Object.keys(address).length > 0) userData.address = address
  return Object.keys(userData).length > 0 ? userData : undefined
}

function buildClickIdsAndUtms(input) {
  return {
    gclid: firstNonEmpty(input.gclid, input.gclid__c, input.hs_google_click_id),
    fbclid: firstNonEmpty(input.fbclid, input.hs_facebook_click_id),
    ttclid: trim(input.ttclid),
    utm_source: trim(input.utm_source__c),
    utm_medium: trim(input.utm_medium__c),
    utm_campaign: trim(input.utm_campaign__c),
    utm_content: trim(input.utm_content__c),
  }
}

/** GA identifiers need statistics consent; the ad-platform cookies need marketing consent. */
function buildCookieFields(input, hasStatisticsConsent) {
  return {
    _ga: hasStatisticsConsent ? trim(input.ga) : '',
    _ga_PK2HK1D1XV: hasStatisticsConsent ? trim(input.ga_session) : '',
    _fbp: trim(input.fbp),
    _fbc: trim(input.fbc),
    _gcl_au: trim(input.gcl_au),
    _ttp: trim(input.ttp),
    li_fat_id: trim(input.li_fat_id),
    np_partnership_attr: trim(input.np_partnership_attr),
  }
}

/** Same contact, event and day gives the same ID, so sGTM can drop a HubSpot retry. */
function buildEventId(input, eventName, nowMs) {
  const contactId = trim(input.hs_object_id)
  if (!contactId) return ''
  const day = new Date(nowMs).toISOString().slice(0, 10)
  return `${contactId}_${eventName}_${day}`
}

function buildSgtmPayload(input, eventName, nowMs = Date.now()) {
  if (!CONVERSIONS.includes(eventName)) {
    throw new Error(`Unknown conversion "${eventName}". Must be guld, diamant or selvbook.`)
  }
  const hasStatisticsConsent = isTrue(input.cookie_consent_statistics)
  return omitEmpty({
    event_name: eventName,
    event_id: buildEventId(input, eventName, nowMs),
    timestamp_micros: String(nowMs * 1000),
    lead_source: deriveLeadSource(input, eventName),
    consent: { marketing: true, statistics: hasStatisticsConsent },
    ...buildCookieFields(input, hasStatisticsConsent),
    ...buildClickIdsAndUtms(input),
    landing_page: trim(input.landing_page),
    page_location: trim(input.page_location),
    ip: trim(input.client_ip_address),
    user_agent: trim(input.client_user_agent),
    leadscore_farve: trim(input.leadscore_farve),
    user_data: buildUserData(input),
  })
}

let httpPostForTests = null

function getHttpPost() {
  if (httpPostForTests) return httpPostForTests
  return axios.post
}

/**
 * HubSpot only retries a run that throws an axios error with status 429 or 5xx, so the
 * error must be an AxiosError. It carries only the status: the runtime logs a thrown
 * error in full, and the request config holds the contact's personal data.
 */
function statusError(status) {
  return new axios.AxiosError(
    `sGTM POST failed with status ${status}`,
    undefined,
    undefined,
    undefined,
    { status, statusText: '', headers: {}, data: undefined, config: undefined },
  )
}

/** Keeps message and code; drops config.data, which holds the contact's personal data. */
function withoutRequestData(error) {
  return new axios.AxiosError(error.message, error.code)
}

function wait(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms))
}

async function postOnce(payload) {
  const response = await getHttpPost()(SGTM_URL, payload, {
    timeout: REQUEST_TIMEOUT_MS,
    headers: { 'Content-Type': 'application/json' },
    validateStatus: () => true,
  })
  if (response.status >= 200 && response.status < 300) return response.status
  throw statusError(response.status)
}

/** Retries a timeout or network error once; HubSpot does not retry those itself. */
async function postToSgtm(payload) {
  for (let attempt = 1; ; attempt++) {
    try {
      return await postOnce(payload)
    } catch (error) {
      if (error.response) throw error
      if (attempt >= MAX_ATTEMPTS) throw withoutRequestData(error)
      console.error(`[sgtmConversion] No response on attempt ${attempt}, retrying:`, error.message)
      await wait(RETRY_DELAY_MS)
    }
  }
}

/** HubSpot retries a thrown 429 or 5xx for up to three days; nothing else is retried. */
function isRetryableByHubSpot(error) {
  if (!error.response) return false
  const status = error.response.status
  return status === 429 || status >= 500
}

function respond({ status, httpStatus, eventName }) {
  return {
    outputFields: {
      sgtm_status: status,
      http_status: httpStatus,
      event_sent: eventName,
    },
  }
}

/** Sends eventName for the contact. Separate from main so tests can cover every event. */
async function sendConversion(input, eventName) {
  if (!CONVERSIONS.includes(eventName)) {
    console.error('[sgtmConversion] EVENT_NAME is not a conversion:', eventName)
    return respond({ status: 'failed', httpStatus: '', eventName: '' })
  }
  if (!isTrue(input.cookie_consent_marketing)) {
    return respond({
      status: 'skipped_no_marketing_consent',
      httpStatus: '',
      eventName: '',
    })
  }
  try {
    const httpStatus = await postToSgtm(buildSgtmPayload(input, eventName))
    return respond({
      status: 'sent',
      httpStatus: String(httpStatus),
      eventName,
    })
  } catch (error) {
    console.error('[sgtmConversion] POST failed:', error.message)
    const httpStatus = error.response ? String(error.response.status) : 'error'
    // Throwing is what makes HubSpot retry, so it wins over the outputs.
    if (isRetryableByHubSpot(error)) throw error
    return respond({ status: 'failed', httpStatus, eventName: '' })
  }
}

/**
 * HubSpot workflow entry point (Node.js 24: async handler, no callback argument).
 * Outputs must be returned as { outputFields: { … } } — not set on event.
 */
exports.main = async (event) => sendConversion(event.inputFields || {}, EVENT_NAME)

module.exports = {
  main: exports.main,
  sendConversion,
  deriveLeadSource,
  buildSgtmPayload,
  toE164Phone,
  setHttpPostForTests(fn) {
    httpPostForTests = fn
  },
  SGTM_URL,
  EVENT_NAME,
  CONVERSIONS,
}
