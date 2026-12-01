// Runs smoke.mjs the way smoke.bicep's job does, against a stand-in for the API and the web app.
import { spawn } from 'node:child_process'
import { createHmac } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { createServer } from 'node:http'
import assert from 'node:assert/strict'
import { test } from 'node:test'

const script = readFileSync(new URL('smoke.mjs', import.meta.url), 'utf8')
// "an ordinary phone-verified proof" from packages/api-contracts/shared/onboarding-proof.vectors.json,
// copied because bicep/ refers to the rest of the repo only by parameter.
const vectors = { secret: 'test-proxy-secret' }
const vector = {
  phone: '+4522334455',
  payload: '{"phone":"+4522334455","exp":1767225600,"purpose":"phone_verified"}',
  token:
    '{"phone":"+4522334455","exp":1767225600,"purpose":"phone_verified"}.yAGcYwF7PATY8ah7butbqP65J--vRlf9WfCQ6-rz7iQ',
}

// What PhoneVerifiedProofRequirementHandler checks of the cookie, held to the shared vector below.
function proofPayload(token, secret) {
  const at = token.lastIndexOf('.')
  const payload = token.slice(0, at)
  const signature = createHmac('sha256', secret).update(payload).digest('base64url')
  return signature === token.slice(at + 1) ? payload : null
}

test('the proof check accepts the shared vector', () => {
  assert.equal(proofPayload(vector.token, vectors.secret), vector.payload)
})

// Answers each route from `routes`, keyed `METHOD path`, and records every request.
async function run(routes) {
  const requests = []
  const server = createServer(async (request, response) => {
    let body = ''
    for await (const chunk of request) body += chunk
    const key = `${request.method} ${request.url}`
    requests.push({ key, cookie: request.headers.cookie, body: body && JSON.parse(body) })
    const [status, answer] = routes[key] ?? [404, {}]
    response.writeHead(status, { 'content-type': 'application/json' })
    response.end(JSON.stringify(answer))
  })
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve))
  const url = `http://127.0.0.1:${server.address().port}`
  const child = spawn(process.execPath, ['--input-type=module', '--eval', script], {
    env: {
      API_URL: `${url}/api`,
      WEB_URL: `${url}/web`,
      ONBOARDING_PROOF_SECRET: vectors.secret,
      SMOKE_PHONE: vector.phone,
      SMOKE_EMAIL: 'smoke+smoke-1-1@finobo.dk',
    },
  })
  let output = ''
  child.stdout.on('data', (data) => (output += data))
  child.stderr.on('data', (data) => (output += data))
  const code = await new Promise((resolve) => child.on('close', resolve))
  server.close()
  return { code, output, requests }
}

const slot = (startsAt) => ({ startsAt, endsAt: startsAt })
const emptyMonths = Object.fromEntries(
  [12, 11].map((m) => [`GET /api/meetings/slots?monthOffset=${m}`, [200, { slots: [] }]]),
)
const figures = {
  monthlySavings: 2140,
  yearlySavings: 26000,
  debtReduction: 0,
  freeEquity: 1185000,
  newMonthlyPayment: 21360,
}
const healthy = {
  'GET /api/health': [200, { status: 'ok' }],
  'GET /web/healthz': [200, 'ok'],
  'POST /api/onboarding/lead': [204, ''],
  'GET /api/onboarding/banks': [200, { banks: [{ name: 'Danske Bank' }], other: null }],
  'POST /api/onboarding/calculate': [200, figures],
  'POST /api/onboarding/economic-check': [204, ''],
  ...emptyMonths,
  'GET /api/meetings/slots?monthOffset=10': [
    200,
    { slots: [slot('2027-09-29T15:00:00+02:00'), slot('2027-09-30T15:30:00+02:00')] },
  ],
  'POST /api/meetings/book': [200, { outcome: 'booked' }],
}

test('books the last free time of the latest month that has one', async () => {
  const { code, output, requests } = await run(healthy)

  assert.equal(code, 0, output)
  assert.deepEqual(
    requests.map((r) => r.key),
    [
      'GET /api/health',
      'GET /web/healthz',
      'POST /api/onboarding/lead',
      'GET /api/onboarding/banks',
      'POST /api/onboarding/calculate',
      'POST /api/onboarding/economic-check',
      'GET /api/meetings/slots?monthOffset=12',
      'GET /api/meetings/slots?monthOffset=11',
      'GET /api/meetings/slots?monthOffset=10',
      'POST /api/meetings/book',
    ],
  )
  const book = requests.at(-1)
  assert.equal(book.body.startsAt, '2027-09-30T15:30:00+02:00')
  assert.equal(book.body.email, 'smoke+smoke-1-1@finobo.dk')
  assert.equal(requests.find((r) => r.key.endsWith('/calculate')).body.bank, 'Danske Bank')
  const posts = requests.filter((r) => r.key.startsWith('POST'))
  assert.ok(posts.every((r) => (r.body.contact ?? r.body).email === book.body.email))
  // Each call must grant marketing consent, or HubSpot quietly gets nothing from it.
  assert.ok(
    posts.every((r) =>
      (r.body.contact ?? r.body).consents.some(
        (c) => c.consentType === 'marketing_information' && c.granted,
      ),
    ),
  )
})

test('answers the economic check with the figures the calculation answered', async () => {
  const { requests } = await run(healthy)

  const check = requests.find((r) => r.key === 'POST /api/onboarding/economic-check')
  assert.equal(check.body.acceptedEconomicCheck, true)
  assert.deepEqual(check.body.result, figures)
})

test('fails when the bank list does not name the bank, before calculating', async () => {
  const { code, output, requests } = await run({
    ...healthy,
    'GET /api/onboarding/banks': [200, { banks: [{ name: 'Nordea' }], other: null }],
  })

  assert.equal(code, 1)
  assert.match(output, /does not list Danske Bank/)
  assert.ok(!requests.some((r) => r.key === 'POST /api/onboarding/calculate'))
})

test('sends a proof the API accepts, for the configured phone', async () => {
  const { requests } = await run(healthy)

  const token = decodeURIComponent(requests.at(-1).cookie.replace('finobo_phone_verified=', ''))
  const payload = JSON.parse(proofPayload(token, vectors.secret))
  assert.deepEqual(Object.keys(payload), ['phone', 'exp', 'purpose'])
  assert.equal(payload.phone, vector.phone)
  assert.equal(payload.purpose, 'phone_verified')
  assert.ok(payload.exp > Date.now() / 1000)
})

test('fails on an error answer and stops there', async () => {
  const { code, output, requests } = await run({
    ...healthy,
    'POST /api/onboarding/calculate': [500, { code: 'internal_error' }],
  })

  assert.equal(code, 1)
  assert.match(output, /onboarding\/calculate answered 500/)
  assert.equal(requests.at(-1).key, 'POST /api/onboarding/calculate')
})

test('fails when the booking was not made by this run', async () => {
  const { code, output } = await run({
    ...healthy,
    'POST /api/meetings/book': [200, { outcome: 'already_booked' }],
  })

  assert.equal(code, 1)
  assert.match(output, /answered already_booked, not booked/)
})

test('fails when no month has a free time', async () => {
  const months = Object.fromEntries(
    Array.from({ length: 13 }, (_, m) => [
      `GET /api/meetings/slots?monthOffset=${m}`,
      [200, { slots: [] }],
    ]),
  )
  const { code, output, requests } = await run({ ...healthy, ...months })

  assert.equal(code, 1)
  assert.match(output, /no free time/)
  assert.ok(!requests.some((r) => r.key === 'POST /api/meetings/book'))
})
