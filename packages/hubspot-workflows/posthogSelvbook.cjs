'use strict'

/**
 * HubSpot workflow custom code: send conversion_selvbook to PostHog when a contact
 * completes Selvbook booking (Konverteringspunkt = Diamant: Selvbook).
 *
 * Separate workflow from sGTM — trigger: Konverteringspunkt changes to Diamant: Selvbook.
 */

const axios = require('axios')

const POSTHOG_CAPTURE_URL = 'https://eu.i.posthog.com/i/v0/e/'
const POSTHOG_PROJECT_TOKEN = 'phc_mAbfwvPSm9GcC8mKAtgRHgJLkzDEdEa55KRk8y9oAdT3'
const REQUEST_TIMEOUT_MS = 8000
const EVENT_NAME = 'conversion_selvbook'

const SELVBOOK_VALUES = new Set(['diamant: selvbook'])

let httpPostForTests = null

function trim(value) {
  if (value === undefined || value === null) return ''
  return String(value).trim()
}

function isTrue(value) {
  return trim(value).toLowerCase() === 'true'
}

function normalizeKonverteringspunkt(value) {
  return trim(value)
    .toLowerCase()
    .replace(/æ/g, 'ae')
    .replace(/ø/g, 'oe')
    .replace(/å/g, 'aa')
    .replace(/\s+/g, ' ')
    .replace(/^diamant:\s*/, 'diamant: ')
}

function isSelvbookConversion(konverteringspunkt) {
  return SELVBOOK_VALUES.has(normalizeKonverteringspunkt(konverteringspunkt))
}

function deriveLeadSource(label) {
  const normalized = trim(label).toLowerCase()
  if (normalized.includes('omlaegningsberegner') || normalized.includes('omlægningsberegner')) {
    return 'calculator'
  }
  return normalized || 'unknown'
}

function isRetryable(error) {
  const status = error.response?.status
  if (status === 429) return true
  if (status >= 500 && status <= 599) return true
  // HubSpot does not retry a timeout, so throwing one would only lose the outputs.
  return false
}

/**
 * HubSpot retries only a thrown axios error with status 429 or 5xx. It carries only the
 * status: the runtime logs a thrown error in full, and the request config holds the
 * contact's ids.
 */
function statusError(status) {
  return new axios.AxiosError(
    `PostHog POST failed with status ${status}`,
    undefined,
    undefined,
    undefined,
    { status, statusText: '', headers: {}, data: undefined, config: undefined },
  )
}

function buildPostHogPayload(input) {
  return {
    api_key: POSTHOG_PROJECT_TOKEN,
    event: EVENT_NAME,
    distinct_id: trim(input.posthog_distinct_id),
    properties: {
      conversion_type: 'selvbook',
      booking_source: 'hubspot',
      lead_source: deriveLeadSource(input.hs_object_source_label),
      conversion_point: trim(input.konverteringspunkt__c),
      hubspot_contact_id: trim(input.hs_object_id),
    },
  }
}

async function postToPostHog(body) {
  const post = httpPostForTests ?? axios.post
  const response = await post(POSTHOG_CAPTURE_URL, body, {
    timeout: REQUEST_TIMEOUT_MS,
    headers: { 'Content-Type': 'application/json' },
  })
  return response.status
}

function respond({ status, httpStatus }) {
  return {
    outputFields: {
      posthog_status: status,
      http_status: httpStatus,
      event_sent: status === 'sent' ? EVENT_NAME : '',
    },
  }
}

async function sendSelvbookConversion(inputFields) {
  const input = inputFields || {}

  if (!isSelvbookConversion(input.konverteringspunkt__c)) {
    return respond({ status: 'skipped_wrong_conversion_point', httpStatus: '' })
  }

  if (!trim(input.posthog_distinct_id)) {
    return respond({ status: 'skipped_no_distinct_id', httpStatus: '' })
  }

  if (!isTrue(input.cookie_consent_statistics)) {
    return respond({ status: 'skipped_no_statistics_consent', httpStatus: '' })
  }

  try {
    const httpStatus = await postToPostHog(buildPostHogPayload(input))
    return respond({ status: 'sent', httpStatus: String(httpStatus) })
  } catch (error) {
    console.error('[posthogSelvbook] POST failed:', error.message)
    const httpStatus = error.response ? String(error.response.status) : 'error'
    // Throwing is what makes HubSpot retry, so it wins over the outputs.
    if (isRetryable(error)) throw statusError(error.response.status)
    return respond({ status: 'failed', httpStatus })
  }
}

/** HubSpot workflow entry point (Node.js 24: async handler, no callback argument). */
exports.main = async (event) => sendSelvbookConversion(event.inputFields || {})

module.exports = {
  main: exports.main,
  sendSelvbookConversion,
  normalizeKonverteringspunkt,
  buildPostHogPayload,
  setHttpPostForTests(fn) {
    httpPostForTests = fn
  },
  POSTHOG_CAPTURE_URL,
  EVENT_NAME,
}
