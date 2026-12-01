import { createServer } from 'node:http'
import type { AddressInfo } from 'node:net'

import * as Sentry from '@sentry/node'
import { expect, it, vi } from 'vitest'

const FORGED_TRACE_ID = '11111111111111111111111111111111'

it('starts its own trace for a request whose headers name one', async () => {
  vi.stubEnv('VITE_SENTRY_DSN', 'http://examplepublickey@127.0.0.1:9/1')
  const { initSentryServer } = await import('../sentry-node')
  initSentryServer()
  // The trace Sentry's fetch instrumentation would hand the API from inside this request.
  const outgoingTraces: (string | undefined)[] = []
  const web = createServer((_request, response) => {
    outgoingTraces.push(Sentry.getTraceData()['sentry-trace'])
    response.end()
  })
  await new Promise<void>((resolve) => web.listen(0, '127.0.0.1', resolve))

  await fetch(`http://127.0.0.1:${(web.address() as AddressInfo).port}`, {
    headers: {
      'sentry-trace': `${FORGED_TRACE_ID}-2222222222222222-1`,
      baggage: `sentry-trace_id=${FORGED_TRACE_ID},sentry-sampled=true`,
    },
  })
  web.close()

  expect(outgoingTraces).toStrictEqual([expect.stringMatching(/^[0-9a-f]{32}-[0-9a-f]{16}/)])
  expect(outgoingTraces[0]).not.toContain(FORGED_TRACE_ID)
})

const TRACE_ID = '0123456789abcdef0123456789abcdef'
const EMAIL = 'user@example.com'

it('sends neither the incoming request body nor anything from incoming baggage', async () => {
  vi.stubEnv('VITE_SENTRY_DSN', 'http://examplepublickey@127.0.0.1:9/1')
  const { initSentryServer } = await import('../sentry-node')
  initSentryServer()
  const requestBodies: Record<string, unknown> = {}
  const traceHeaders: Record<string, unknown> = {}
  Sentry.getClient()?.on('beforeEnvelope', ([header, items]) => {
    for (const [{ type }, payload] of items) {
      if (type === 'event' || type === 'transaction') {
        requestBodies[type] = (payload as { request?: { data?: unknown } }).request?.data ?? 'none'
        traceHeaders[type] = header.trace
      }
    }
  })
  const web = createServer((request, response) => {
    // The SDK captures a body only as the handler reads it.
    request
      .on('data', () => {})
      .on('end', () => {
        Sentry.captureException(new Error('server function failed'))
        response.end()
      })
  })
  await new Promise<void>((resolve) => web.listen(0, '127.0.0.1', resolve))

  await fetch(`http://127.0.0.1:${(web.address() as AddressInfo).port}/_serverFn/x`, {
    method: 'POST',
    headers: {
      'content-type': 'application/json',
      'sentry-trace': `${TRACE_ID}-0123456789abcdef-1`,
      baggage: `sentry-trace_id=${TRACE_ID},sentry-transaction=${EMAIL}`,
    },
    body: JSON.stringify({ t: { k: ['name'], v: ['Jens Hansen'] } }),
  })
  web.close()
  await Sentry.flush()

  expect(requestBodies).toStrictEqual({ event: 'none', transaction: 'none' })
  expect(Object.keys(traceHeaders).sort()).toStrictEqual(['event', 'transaction'])
  expect(JSON.stringify(traceHeaders)).not.toContain(TRACE_ID)
  expect(JSON.stringify(traceHeaders)).not.toContain(EMAIL)
})
