import * as Sentry from '@sentry/react'
import { describe, expect, it } from 'vitest'

import { scrubBeforeSend, scrubBeforeSendTransaction } from '../sentry-pii-scrubber'

const PUBLIC_KEY = 'examplepublickey'
const EMAIL = 'user@example.com'

function circularMetadata(): Record<string, unknown> {
  const metadata: Record<string, unknown> = { dynamicSamplingContext: { public_key: PUBLIC_KEY } }
  metadata.capturedSpanScope = metadata
  return metadata
}

describe('scrubBeforeSend', () => {
  it("keeps the circular metadata's public key, and personal data only on the error event itself", () => {
    const sdkProcessingMetadata = circularMetadata()
    const event = { message: EMAIL, breadcrumbs: [{ message: EMAIL }], sdkProcessingMetadata }

    expect(scrubBeforeSend(event)).toStrictEqual({
      message: EMAIL,
      breadcrumbs: [{ message: '[Filtered]' }],
      sdkProcessingMetadata,
    })
  })

  it('passes an event without a sampling context through', () => {
    const event = { message: 'checkout', sdkProcessingMetadata: {} }

    expect(scrubBeforeSend(event)).toEqual(event)
  })

  it('drops an event it cannot redact', () => {
    expect(scrubBeforeSend({ extra: { size: 1n }, sdkProcessingMetadata: {} })).toBeNull()
  })

  it('drops an event whose sampling context it cannot redact', () => {
    const sdkProcessingMetadata = {
      dynamicSamplingContext: { public_key: PUBLIC_KEY, sample_rate: 1n },
    }

    expect(scrubBeforeSend({ message: 'checkout', sdkProcessingMetadata })).toBeNull()
  })
})

describe('scrubBeforeSendTransaction', () => {
  it('keeps the circular metadata and filters personal data', () => {
    const sdkProcessingMetadata = circularMetadata()
    const transaction = { transaction: EMAIL, sdkProcessingMetadata }

    expect(scrubBeforeSendTransaction(transaction)).toStrictEqual({
      transaction: '[Filtered]',
      sdkProcessingMetadata,
    })
  })
})

describe('the browser SDK with the scrubber', () => {
  it('filters the span name from the trace header and keeps its public key and trace fields', async () => {
    const traceHeaders: unknown[] = []
    Sentry.init({
      dsn: `https://${PUBLIC_KEY}@o1.ingest.sentry.io/1`,
      tracesSampleRate: 1,
      beforeSend: scrubBeforeSend,
      beforeSendTransaction: scrubBeforeSendTransaction,
      transport: () => ({
        send: (envelope) => {
          traceHeaders.push(envelope[0].trace)
          return Promise.resolve({})
        },
        flush: () => Promise.resolve(true),
      }),
    })

    Sentry.startSpan({ name: `checkout ${EMAIL}` }, () => Sentry.captureException(new Error(EMAIL)))
    await Sentry.flush()

    const traceHeader = expect.objectContaining({
      public_key: PUBLIC_KEY,
      transaction: 'checkout [Filtered]',
      trace_id: expect.stringMatching(/^[0-9a-f]{32}$/),
      sample_rand: expect.stringMatching(/^[0-9.e-]+$/),
      sampled: 'true',
      environment: 'production',
    })
    expect(traceHeaders).toStrictEqual([traceHeader, traceHeader])
    expect(JSON.stringify(traceHeaders)).not.toContain(EMAIL)
  })
})
