/** The inMobile half of the fake: an inbox per recipient, one writer (the API) and one reader (the journey). */
import { z } from 'zod'

import type { FakeResponse } from './response.ts'

const outgoingSms = z.object({ messages: z.array(z.object({ to: z.string(), text: z.string() })) })

/** Keyed by the recipient as inMobile receives it: country code and eight digits, no `+`. */
const inboxes = new Map<string, string[]>()

/** `POST v4/sms/outgoing`: a body without the `messages` array is a 400, as the provider refuses it. */
export function receive(body: unknown): FakeResponse {
  const parsed = outgoingSms.safeParse(body)
  if (!parsed.success)
    return { status: 400, body: { error: 'expected { messages: [{ to, text }] }' } }
  for (const { to, text } of parsed.data.messages)
    inboxes.set(to, [...(inboxes.get(to) ?? []), text])
  return { status: 200, body: {} }
}

/** `GET /_e2e/sms/{msisdn}`: every text sent to that number this run, oldest first. */
export function inbox(msisdn: string): FakeResponse {
  return { status: 200, body: { texts: inboxes.get(msisdn) ?? [] } }
}
