// The staging smoke test. smoke.bicep's job runs it in the web image with `node --eval`, right after a
// release. Any failure exits 1, which fails the job and so the release.
import { createHmac } from 'node:crypto'

function fail(message) {
  console.error(`smoke failed: ${message}`)
  process.exit(1)
}

function required(name) {
  return process.env[name] || fail(`${name} is not set`)
}

const apiUrl = required('API_URL')
const webUrl = required('WEB_URL')
const secret = required('ONBOARDING_PROOF_SECRET')
const phone = required('SMOKE_PHONE')
// A new person each run: smoke-staging.yml passes a plus address named after the run, which the release's
// Teams notice shows. The same person asking for a time they already hold gets `already_booked` and books
// nothing, so a fixed address would stop testing the booking after its first run.
const email = required('SMOKE_EMAIL')

// The phone-verified proof POST /otp/verify would mint, signed as OnboardingProofCodec signs it
// (docs/api/shared/proof-chain.md). Minted here because the code arrives by SMS, which a job cannot
// read. `purpose` last: the key order is part of the signature.
const payload = JSON.stringify({
  phone,
  exp: Math.floor(Date.now() / 1000) + 600,
  purpose: 'phone_verified',
})
const proof = `${payload}.${createHmac('sha256', secret).update(payload).digest('base64url')}`
const cookie = `finobo_phone_verified=${encodeURIComponent(proof)}`

async function call(method, url, body) {
  const response = await fetch(url, {
    method,
    headers: body ? { 'content-type': 'application/json', cookie } : {},
    body: body && JSON.stringify(body),
    signal: AbortSignal.timeout(30_000),
  }).catch((error) => fail(`${method} ${url}: ${error.message}`))
  const text = await response.text()
  // The body names no person: an error envelope, or figures and times.
  if (!response.ok) fail(`${method} ${url} answered ${response.status}: ${text}`)
  console.log(`${method} ${url}: ${response.status}`)
  return text
}

await call('GET', `${apiUrl}/health`)
await call('GET', `${webUrl}/healthz`)

// Every call below grants marketing consent, so each reaches staging's HubSpot sandbox. Together they
// fill every contact property the upload maps (docs/api/shared/hubspot-upload.md), so a person can open
// the run's contact there and check each field by hand. Nothing here reads it back.
const consents = [{ consentType: 'marketing_information', granted: true }]

// The contact step's lead: the name, the phone and the attribution, both cookie consents granted.
await call('POST', `${apiUrl}/onboarding/lead`, {
  contact: { firstName: 'Smoke', lastName: 'Test', email, phone, consents },
  attribution: {
    utmSource: 'facebook',
    utmMedium: 'paid_social',
    utmCampaign: 'omlaegning_efteraar_2026',
    utmTerm: 'omlaeg boliglaan',
    utmContent: 'video_familie_15s',
    gclid: 'Cj0KCQiA-smoke-gclid',
    fbclid: 'IwAR-smoke-fbclid',
    ttclid: 'smoke-ttclid',
    hutk: '0a1b2c3d4e5f60718293a4b5c6d7e8f9',
    npPartnershipAttr: 'smoke-partner',
    ga: 'GA1.1.1234567890.1763560000',
    gaSession: 'GS2.1.s1763560000$o1$g1$t1763560300$j0$l0$h0',
    fbp: 'fb.1.1763560000000.1234567890',
    fbc: 'fb.1.1763560000000.IwAR-smoke-fbclid',
    gclAu: '1.1.1234567890.1763560000',
    ttp: 'smoke-ttp',
    liFatId: 'smoke-li-fat-id',
    landingPage:
      'https://www.finobo.dk/omlaegning?utm_source=facebook&utm_medium=paid_social&utm_campaign=omlaegning_efteraar_2026',
  },
  visit: {
    cookieConsentMarketing: true,
    cookieConsentStatistics: true,
    pageLocation: `${webUrl}/onboarding`,
    userAgent:
      'Mozilla/5.0 (iPhone; CPU iPhone OS 18_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.6 Mobile/15E148 Safari/604.1',
    posthogDistinctId: '019a9c3e-5b7a-7c1d-9e2f-0a1b2c3d4e5f',
  },
})

// The bank as the web app picks it, by its name in the list. The API sends HubSpot its option value.
const { banks } = JSON.parse(await call('GET', `${apiUrl}/onboarding/banks`))
const bank =
  banks.find((listed) => listed.name === 'Danske Bank')?.name ??
  fail('GET /onboarding/banks does not list Danske Bank')

// Every loan kind up to its slot count, and every goal. Each mortgage's subtype has no option of its
// own, so every slot's variable-rate text property is filled too. The slug lets the API look up the
// public valuation and dates; when Raadtilbolig has nothing for it, those fields stay empty.
const calculation = JSON.parse(
  await call('POST', `${apiUrl}/onboarding/calculate`, {
    propertyValue: 5350000,
    valueSource: 'avm',
    loans: [
      {
        category: 'realkredit',
        remainingDebt: 1450000,
        interestRate: 3.92,
        remainingTermYears: 24,
        rateType: 'variabel',
        repayment: 'afdrag',
        variableSubtype: 'F4',
        refinancingDate: '2027-04-01',
      },
      {
        category: 'realkredit',
        remainingDebt: 620000,
        interestRate: 4.35,
        remainingTermYears: 18,
        rateType: 'variabel',
        repayment: 'afdragsfri',
        variableSubtype: 'F10',
        refinancingDate: '2030-01-01',
      },
      {
        category: 'realkredit',
        remainingDebt: 380000,
        interestRate: 4.6,
        remainingTermYears: 28,
        rateType: 'variabel',
        repayment: 'afdrag',
        variableSubtype: 'OTHER',
        otherVariableRateType: 'Cibor6 med renteloft på 6 %',
        refinancingDate: '2027-01-01',
        note: 'Tillægslån fra 2021 til ny altan',
      },
      {
        category: 'banklaan',
        remainingDebt: 310000,
        interestRate: 6.25,
        remainingTermYears: 15,
        rateType: 'variabel',
        repayment: 'afdrag',
        note: 'Boliglån til nyt køkken',
      },
      {
        category: 'banklaan',
        remainingDebt: 140000,
        interestRate: 7.1,
        remainingTermYears: 10,
        rateType: 'fast',
        repayment: 'afdrag',
      },
      { category: 'car', remainingDebt: 185000, interestRate: 5.95, monthlyPayment: 3450 },
      { category: 'car', remainingDebt: 62000, interestRate: 7.4, monthlyPayment: 1600 },
      { category: 'consumer', remainingDebt: 48000, interestRate: 14.9, monthlyPayment: 1850 },
      { category: 'consumer', remainingDebt: 15000, interestRate: 19.5, monthlyPayment: 900 },
      { category: 'student', remainingDebt: 96000, interestRate: 4, monthlyPayment: 1100 },
      { category: 'student', remainingDebt: 54000, interestRate: 4, monthlyPayment: 650 },
      { category: 'family', remainingDebt: 100000, interestRate: 0, monthlyPayment: 2000 },
      // 0 kr a month is a family loan not being paid off, and HubSpot gets the 0.
      { category: 'family', remainingDebt: 40000, interestRate: 2, monthlyPayment: 0 },
    ],
    email,
    consents,
    property: {
      address: 'Njalsgade 21',
      zipCode: 2300,
      city: 'København S',
      propertyType: 'Ejerlejlighed',
      squareMeters: 118,
      estimatedValue: 5350000,
      bbrNumber: '100012345',
      estimatedValueSignal: 'avm',
      estimatedValueSource: 'raadtilbolig',
      enrichmentData: { slug: 'njalsgade-21-2300-kobenhavn-s' },
    },
    goals: [
      { kind: 'renovation' },
      { kind: 'investing' },
      { kind: 'room' },
      { kind: 'purchase' },
      { kind: 'overview' },
      { kind: 'move' },
      { kind: 'other', freeText: 'Vi vil gerne samle de små lån og have råd til en større bil.' },
    ],
    household: { adults: 2, children: 3 },
    bank,
    fixedMonthlyExpenses: 18450,
    income: { firstAdultGrossMonthlySalary: 52000, secondAdultGrossMonthlySalary: 44500 },
  }),
)

// The answer to the economic check, with the figures the calculation answered, as the browser sends them.
await call('POST', `${apiUrl}/onboarding/economic-check`, {
  acceptedEconomicCheck: true,
  email,
  consents,
  result: {
    monthlySavings: calculation.monthlySavings,
    yearlySavings: calculation.yearlySavings,
    debtReduction: calculation.debtReduction,
    freeEquity: calculation.freeEquity,
    newMonthlyPayment: calculation.newMonthlyPayment,
  },
})

// The last free time in the booking window, far from the times people test with by hand.
let slot
for (let monthOffset = 12; !slot && monthOffset >= 0; monthOffset--) {
  const { slots } = JSON.parse(
    await call('GET', `${apiUrl}/meetings/slots?monthOffset=${monthOffset}`),
  )
  slot = slots.at(-1)
}
if (!slot) fail('no free time in the next 12 months, so there is nothing to book')

// Booking requires marketing consent, so this one reaches HubSpot, staging's sandbox.
const booking = JSON.parse(
  await call('POST', `${apiUrl}/meetings/book`, {
    firstName: 'Smoke',
    lastName: 'Test',
    email,
    startsAt: slot.startsAt,
    consents,
  }),
)
if (booking.outcome !== 'booked')
  fail(`booking ${slot.startsAt} answered ${booking.outcome}, not booked`)
console.log(`booked ${slot.startsAt}`)
