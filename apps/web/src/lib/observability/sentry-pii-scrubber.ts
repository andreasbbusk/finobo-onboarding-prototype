import { scrub, scrubErrorEvent } from '@finobo/pii-redaction'

type SamplingContext = { public_key?: string }

type SentryPayload = { sdkProcessingMetadata?: { dynamicSamplingContext?: SamplingContext } }

/** `beforeSend`: the error event redacted per its tiers, or null to drop it when redaction fails. */
export function scrubBeforeSend<Event extends SentryPayload>(event: Event): Event | null {
  return scrubAroundMetadata(event, scrubErrorEvent)
}

/** `beforeSendTransaction`: the transaction with every rule applied, or null to drop it. */
export function scrubBeforeSendTransaction<Event extends SentryPayload>(
  event: Event,
): Event | null {
  return scrubAroundMetadata(event, scrub)
}

// Only the sampling context in sdkProcessingMetadata ships, as the envelope's trace header; the rest
// holds a circular span scope, so walking all of it would drop every transaction.
function scrubAroundMetadata<Event extends SentryPayload>(
  event: Event,
  redact: (payload: unknown) => unknown,
): Event | null {
  const { sdkProcessingMetadata, ...payload } = event
  const scrubbed = redact(payload)
  const samplingContext = sdkProcessingMetadata?.dynamicSamplingContext
  const scrubbedSamplingContext = samplingContext && scrubSamplingContext(samplingContext)
  if (scrubbed === null || scrubbedSamplingContext === null) return null
  // The walk returns the event's own JSON form, so the shape is the one it was given.
  return {
    ...(scrubbed as Event),
    sdkProcessingMetadata: {
      ...sdkProcessingMetadata,
      dynamicSamplingContext: scrubbedSamplingContext,
    },
  }
}

// The rules filter every key ending in "key", but Sentry reads public_key, the trace root's DSN key.
function scrubSamplingContext({ public_key, ...samplingContext }: SamplingContext): object | null {
  const scrubbed = scrub(samplingContext)
  return scrubbed === null ? null : { ...(scrubbed as object), public_key }
}
