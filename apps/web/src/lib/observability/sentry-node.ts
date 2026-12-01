import { subscribe } from 'node:diagnostics_channel'
import type { IncomingMessage } from 'node:http'

import * as Sentry from '@sentry/node'

import { clientEnv, resolveWebAppUrl } from '~/lib/env'

import { sentryEnvironmentOptions } from './sentry-environment'
import { scrubBeforeSend, scrubBeforeSendTransaction } from './sentry-pii-scrubber'

// Anyone can send these, and Sentry would continue the trace they name, sampling and all, into the API call.
const INCOMING_TRACE_HEADERS = ['sentry-trace', 'baggage']

let initialized = false

export function initSentryServer(): void {
  if (initialized) return
  initialized = true
  const dsn = clientEnv.VITE_SENTRY_DSN
  if (!dsn) return
  subscribe('http.server.request.start', dropIncomingTraceHeaders)
  Sentry.init({
    dsn,
    release: clientEnv.VITE_SENTRY_RELEASE,
    ...sentryEnvironmentOptions(URL.parse(resolveWebAppUrl() ?? '')?.hostname ?? ''),
    // A server function's body is seroval JSON, whose keys the redaction rules cannot see.
    integrations: [Sentry.httpIntegration({ maxIncomingRequestBodySize: 'none' })],
    beforeSend: scrubBeforeSend,
    beforeSendTransaction: scrubBeforeSendTransaction,
  })
}

// Node publishes { request, response, socket, server } here before the server emits the request,
// so Sentry never sees the removed headers.
function dropIncomingTraceHeaders(message: unknown): void {
  const { request } = message as { request: IncomingMessage }
  for (const header of INCOMING_TRACE_HEADERS) delete request.headers[header]
}
