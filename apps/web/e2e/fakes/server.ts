/**
 * The one fake server, started by Playwright as `node e2e/fakes/server.ts`. An unknown route is a
 * 501 naming the call. It checks no credentials or bearer tokens, so a run does not prove the API sends them.
 */
import { createServer, type IncomingMessage } from 'node:http'

import { FAKE_PREFIX, PORTS } from '../stack/settings.ts'
import { autocomplete, housing, issueToken } from './raadtilbolig.ts'
import type { FakeResponse } from './response.ts'

let customerSequence = 0

interface Route {
  method: 'GET' | 'POST'
  /** Matched against the whole path; the first capture group goes to `answer`. */
  path: RegExp
  answer: (capture: string) => FakeResponse
}

const ROUTES: readonly Route[] = [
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

function answerFor(request: IncomingMessage, pathname: string): FakeResponse {
  const route = ROUTES.find(
    (candidate) => candidate.method === request.method && candidate.path.test(pathname),
  )
  if (route) return route.answer(route.path.exec(pathname)?.[1] ?? '')
  const error = `no fake for ${request.method} ${pathname}`
  process.stderr.write(`${error}\n`)
  return { status: 501, body: { error } }
}

createServer((request, response) => {
  let answer: FakeResponse
  try {
    const { pathname } = new URL(request.url ?? '/', 'http://fake')
    answer = answerFor(request, pathname)
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error)
    process.stderr.write(`fake failed on ${request.method} ${request.url}: ${message}\n`)
    answer = { status: 500, body: { error: message } }
  }
  response
    .writeHead(answer.status, { 'content-type': 'application/json' })
    .end(answer.body === undefined ? undefined : JSON.stringify(answer.body))
}).listen(PORTS.fakes, '127.0.0.1')
