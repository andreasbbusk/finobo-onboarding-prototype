/**
 * The one fake server, started by Playwright as `node e2e/fakes/server.ts`. An unknown route is a
 * 501 naming the call. It checks no credentials or bearer tokens, so a run does not prove the API sends them.
 */
import { createServer, type IncomingMessage } from 'node:http'

import { FAKE_PREFIX, PORTS } from '../stack/settings.ts'
import { inbox, receive } from './inmobile.ts'
import { autocomplete, housing, issueToken } from './raadtilbolig.ts'
import type { FakeResponse } from './response.ts'

let customerSequence = 0

interface Route {
  method: 'GET' | 'POST'
  /** Matched against the whole path; the first capture group goes to `answer`. */
  path: RegExp
  answer: (capture: string, body: unknown) => FakeResponse
}

const ROUTES: readonly Route[] = [
  {
    method: 'POST',
    path: new RegExp(`^${FAKE_PREFIX.inMobile}v4/sms/outgoing$`),
    answer: (_, body) => receive(body),
  },
  {
    method: 'POST',
    path: new RegExp(`^${FAKE_PREFIX.raadtilbolig}oauth2/token$`),
    answer: () => issueToken(),
  },
  {
    method: 'GET',
    path: new RegExp(`^${FAKE_PREFIX.raadtilbolig}v3/autocomplete/(.+)$`),
    answer: (query) => autocomplete(query),
  },
  {
    method: 'GET',
    path: new RegExp(`^${FAKE_PREFIX.raadtilbolig}v3/bolig/(.+)$`),
    answer: (slug) => housing(slug),
  },
  {
    method: 'GET',
    path: new RegExp(`^${FAKE_PREFIX.control}sms/(\\d+)$`),
    answer: (msisdn) => inbox(msisdn),
  },
  {
    // One counter for the server's lifetime, so a re-run against a live stack never reuses an identity.
    method: 'POST',
    path: new RegExp(`^${FAKE_PREFIX.control}customers$`),
    answer: () => ({ status: 200, body: { seq: ++customerSequence } }),
  },
  {
    method: 'GET',
    path: new RegExp(`^${FAKE_PREFIX.control}health$`),
    answer: () => ({ status: 200 }),
  },
]

async function readJson(request: IncomingMessage): Promise<unknown> {
  const chunks: Buffer[] = []
  for await (const chunk of request) chunks.push(chunk as Buffer)
  const text = Buffer.concat(chunks).toString('utf8')
  // The token call is form-encoded and its body is ignored.
  try {
    return JSON.parse(text)
  } catch {
    return undefined
  }
}

function answerFor(request: IncomingMessage, pathname: string, body: unknown): FakeResponse {
  const route = ROUTES.find(
    (candidate) => candidate.method === request.method && candidate.path.test(pathname),
  )
  if (route) return route.answer(route.path.exec(pathname)?.[1] ?? '', body)
  const error = `no fake for ${request.method} ${pathname}`
  process.stderr.write(`${error}\n`)
  return { status: 501, body: { error } }
}

createServer(async (request, response) => {
  let answer: FakeResponse
  try {
    const { pathname } = new URL(request.url ?? '/', 'http://fake')
    const body = request.method === 'POST' ? await readJson(request) : undefined
    answer = answerFor(request, pathname, body)
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error)
    process.stderr.write(`fake failed on ${request.method} ${request.url}: ${message}\n`)
    answer = { status: 500, body: { error: message } }
  }
  response
    .writeHead(answer.status, { 'content-type': 'application/json' })
    .end(answer.body === undefined ? undefined : JSON.stringify(answer.body))
}).listen(PORTS.fakes, '127.0.0.1')
