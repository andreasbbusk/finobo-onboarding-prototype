#!/usr/bin/env node
// Regenerates apps/api/src/FinoboPlatform.Infrastructure/Raadtilbolig/Seed/homes.json.
// The first 5 homes of the current file stay as they are (tests use them); the rest are real Danish addresses
// from OpenStreetMap Overpass (cached in scripts/.cache/overpass/) with invented facts and loans, from a fixed seed.
// Usage: node scripts/generate-seeded-homes.mjs
import { mkdir, readFile, writeFile } from 'node:fs/promises'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const homesPath = join(
  root,
  'apps/api/src/FinoboPlatform.Infrastructure/Raadtilbolig/Seed/homes.json',
)
const cacheDir = join(root, 'scripts/.cache/overpass')
const FIXED = 5
const PER_POSTCODE = 12
const SEED = 20260101

// postcode: [city, south, west, north, east, kind]; kind: central | premium | city | holiday
const AREAS = {
  1360: ['København K', 55.675, 12.565, 55.695, 12.6, 'central'],
  2000: ['Frederiksberg', 55.665, 12.49, 55.69, 12.54, 'central'],
  2500: ['Valby', 55.65, 12.46, 55.68, 12.53, 'premium'],
  2800: ['Kongens Lyngby', 55.75, 12.48, 55.8, 12.54, 'premium'],
  2900: ['Hellerup', 55.72, 12.52, 55.75, 12.59, 'premium'],
  8000: ['Aarhus C', 56.14, 10.19, 56.18, 10.23, 'central'],
  8200: ['Aarhus N', 56.17, 10.15, 56.21, 10.22, 'premium'],
  8210: ['Aarhus V', 56.12, 10.1, 56.17, 10.18, 'premium'],
  5000: ['Odense C', 55.38, 10.36, 55.42, 10.42, 'central'],
  9000: ['Aalborg', 57.02, 9.88, 57.07, 9.96, 'central'],
  6700: ['Esbjerg', 55.45, 8.4, 55.5, 8.48, 'city'],
  8900: ['Randers C', 56.44, 10.0, 56.48, 10.07, 'city'],
  6000: ['Kolding', 55.47, 9.44, 55.52, 9.51, 'city'],
  8700: ['Horsens', 55.84, 9.82, 55.88, 9.89, 'city'],
  7100: ['Vejle', 55.68, 9.5, 55.74, 9.59, 'city'],
  4000: ['Roskilde', 55.62, 12.05, 55.67, 12.11, 'city'],
  7400: ['Herning', 56.11, 8.94, 56.17, 9.02, 'city'],
  8600: ['Silkeborg', 56.14, 9.5, 56.2, 9.59, 'city'],
  4700: ['Næstved', 55.2, 11.73, 55.26, 11.79, 'city'],
  8800: ['Viborg', 56.42, 9.37, 56.48, 9.44, 'city'],
  4600: ['Køge', 55.43, 12.16, 55.48, 12.22, 'city'],
  3400: ['Hillerød', 55.9, 12.28, 55.95, 12.34, 'city'],
  5700: ['Svendborg', 55.03, 10.58, 55.09, 10.65, 'city'],
  9990: ['Skagen', 57.7, 10.56, 57.75, 10.62, 'holiday'],
  3100: ['Hornbæk', 56.07, 12.43, 56.11, 12.49, 'holiday'],
  6857: ['Blåvand', 55.53, 8.07, 55.58, 8.15, 'holiday'],
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms))

async function overpass(postcode, [, s, w, n, e]) {
  const file = join(cacheDir, `${postcode}.json`)
  try {
    return JSON.parse(await readFile(file, 'utf8'))
  } catch {}
  const data = `[out:json][timeout:60];nwr["addr:street"]["addr:housenumber"]["addr:postcode"="${postcode}"](${s},${w},${n},${e});out tags;`
  for (let attempt = 0, delay = 10; attempt < 5; attempt++, delay = Math.min(delay * 2, 60)) {
    try {
      const res = await fetch(
        process.env.OVERPASS_URL ?? 'https://overpass-api.de/api/interpreter',
        {
          method: 'POST',
          headers: {
            'User-Agent': 'finobo-prototype-seed/0.1',
            'Content-Type': 'application/x-www-form-urlencoded',
          },
          body: new URLSearchParams({ data }),
        },
      )
      if (res.ok) {
        const tags = (await res.json()).elements.map((el) => el.tags)
        await mkdir(cacheDir, { recursive: true })
        await writeFile(file, JSON.stringify(tags))
        await sleep(2000)
        return tags
      }
      console.error(`${postcode}: HTTP ${res.status}, retry in ${delay}s`)
    } catch (err) {
      console.error(`${postcode}: ${err.message}, retry in ${delay}s`)
    }
    await sleep(delay * 1000)
  }
  throw new Error(`Overpass failed for ${postcode}`)
}

function mulberry32(seed) {
  let a = seed >>> 0
  return () => {
    a = (a + 0x6d2b79f5) >>> 0
    let t = a
    t = Math.imul(t ^ (t >>> 15), t | 1)
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61)
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
}

const slugify = (text) =>
  text
    .toLowerCase()
    .replace(/æ/g, 'ae')
    .replace(/ø/g, 'o')
    .replace(/å/g, 'a')
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-|-$/g, '')

function pickAddresses(tags, rand) {
  const seen = new Set()
  const all = tags
    .filter(
      (t) =>
        /^[1-9]\d{0,2}[A-Z]?$/.test(t['addr:housenumber']) &&
        /^[\p{L}][\p{L} .'-]*$/u.test(t['addr:street']),
    )
    .map((t) => ({ street: t['addr:street'], no: t['addr:housenumber'], city: t['addr:city'] }))
    .filter((a) => !seen.has(`${a.street} ${a.no}`) && seen.add(`${a.street} ${a.no}`))
    .sort((a, b) => `${a.street} ${a.no}`.localeCompare(`${b.street} ${b.no}`, 'da'))
  // Fisher-Yates with the seeded PRNG, then one per street first and the rest after.
  for (let i = all.length - 1; i > 0; i--) {
    const j = Math.floor(rand() * (i + 1))
    ;[all[i], all[j]] = [all[j], all[i]]
  }
  const streets = new Set()
  const firsts = all.filter((a) => !streets.has(a.street) && streets.add(a.street))
  return [...firsts, ...all.filter((a) => !firsts.includes(a))].slice(0, PER_POSTCODE)
}

const weighted = (rand, entries) => {
  let r = rand() * entries.reduce((sum, [, w]) => sum + w, 0)
  for (const [value, w] of entries) if ((r -= w) < 0) return value
  return entries.at(-1)[0]
}
const between = (rand, lo, hi) => lo + rand() * (hi - lo)
const intBetween = (rand, lo, hi) => Math.floor(between(rand, lo, hi + 1))
const roundTo = (n, step) => Math.round(n / step) * step
const pick = (rand, list) => list[Math.floor(rand() * list.length)]
const fixed = (n, d) => Number(n.toFixed(d))

const TYPE_WEIGHTS = {
  city: [
    ['house', 44],
    ['owner_apartment', 20],
    ['terraced_house', 15],
    ['housing_cooperative', 7],
    ['public_housing', 3],
    ['plot', 3],
    ['building_on_leased_plot', 3],
    ['building', 3],
    [undefined, 2],
  ],
  premium: [
    ['house', 32],
    ['owner_apartment', 33],
    ['terraced_house', 14],
    ['housing_cooperative', 8],
    ['public_housing', 3],
    ['plot', 3],
    ['building_on_leased_plot', 3],
    ['building', 2],
    [undefined, 2],
  ],
  central: [
    ['house', 8],
    ['owner_apartment', 62],
    ['terraced_house', 6],
    ['housing_cooperative', 12],
    ['public_housing', 4],
    ['building', 4],
    ['building_on_leased_plot', 2],
    [undefined, 2],
  ],
  holiday: [
    ['vacation_home', 68],
    ['house', 18],
    ['terraced_house', 4],
    ['plot', 5],
    ['owner_apartment', 3],
    [undefined, 2],
  ],
}
const AREA_RANGE = {
  house: [90, 220],
  owner_apartment: [45, 120],
  terraced_house: [80, 150],
  vacation_home: [50, 120],
  housing_cooperative: [45, 100],
  public_housing: [50, 95],
  building_on_leased_plot: [70, 140],
  building: [100, 400],
}
const SQM_PRICE = { central: [38000, 65000], premium: [35000, 60000], city: [20000, 38000] }
const HOLIDAY_SQM = { 9990: [42000, 65000], 3100: [45000, 65000], 6857: [25000, 45000] }

const MORTGAGE_VARIANTS = {
  Fastforrentet: [1.0, 5.0],
  CITA6: [2.5, 4.2],
  F1: [2.4, 3.8],
  F3: [2.6, 4.0],
  F5: [2.8, 4.3],
  Variabelt: [2.0, 4.5],
}
const BANK_VARIANTS = { Variabelt: [4.5, 8.5], Fastforrentet: [4.0, 7.0] }
const MORTGAGE_LENDERS = [
  ['Totalkredit'],
  ['Nykredit'],
  ['Realkredit Danmark'],
  ['Jyske Realkredit', 13409838],
  ['Nordea Kredit'],
  ['DLR Kredit'],
  ['BRFkredit'],
]
const BANK_LENDERS = [
  ['DANSKE BANK A/S', 61126228],
  ['Jyske Bank A/S', 17616617],
  ['Nordea Danmark', 25992180],
  ['Sydbank A/S'],
  ['Spar Nord Bank A/S'],
  ['Arbejdernes Landsbank A/S'],
]
const SUBMITTER_VATS = [61126228, 17616617, 25992180]
const FREE = ['normal_free_market', 'Almindelig fri handel', 'partial_normal_free_market']
const NOT_FREE = ['family_transfer', 'Familieoverdragelse']

function loan(rand, kind, principal, nearlyPaid) {
  const mortgage = kind === 'mortgage'
  const variant = pick(rand, Object.keys(mortgage ? MORTGAGE_VARIANTS : BANK_VARIANTS))
  const [lo, hi] = (mortgage ? MORTGAGE_VARIANTS : BANK_VARIANTS)[variant]
  const [lender, vat] = pick(rand, mortgage ? MORTGAGE_LENDERS : BANK_LENDERS)
  const out = {
    loan_type: mortgage ? 'Realkredit lån' : 'Bank lån',
    principal_balance: Math.max(roundTo(principal, 1000), 10000),
    interest_rate: fixed(between(rand, lo, hi), 2),
    contribution_rate: mortgage ? fixed(between(rand, 0.3, 1.5), 2) : 0,
    remaining_loan_term: fixed(
      nearlyPaid ? between(rand, 3, 8) : between(rand, mortgage ? 8 : 3, mortgage ? 30 : 15),
      1,
    ),
    loan_variant: variant,
    lender,
  }
  if (vat) out.lender_vat = vat
  if (mortgage && rand() < 0.5) out.registration_submitter_vat = pick(rand, SUBMITTER_VATS)
  return out
}

const LOAN_PATTERNS = [
  ['none', 18],
  ['mortgage', 45],
  ['mortgage+bank', 22],
  ['bank', 5],
  ['mortgage+mortgage', 7],
  ['mortgage+mortgage+bank', 3],
]

function makeHome(rand, a, postcode, [city, , , , , kind], n, stats) {
  const home = {
    address: `${a.street} ${a.no}, ${postcode} ${a.city || city}`,
    address_slug: '',
    property_id: 200000000 + n,
  }
  home.address_slug = slugify(home.address)
  const city_ = a.city || city
  const base = { postal_code: String(postcode), city: city_ }

  if (rand() < 0.05) {
    stats.source.nothing++
    stats.loan.none++
    return { ...home, ...base }
  }

  const type = weighted(rand, TYPE_WEIGHTS[kind])
  const plot = type === 'plot'
  const [amin, amax] = AREA_RANGE[type] ?? AREA_RANGE.house
  const area = plot ? 0 : intBetween(rand, amin, amax)
  const [pmin, pmax] = kind === 'holiday' ? HOLIDAY_SQM[postcode] : SQM_PRICE[kind]
  const value = plot
    ? roundTo(between(rand, 300000, 1200000), 5000)
    : roundTo(area * between(rand, pmin, pmax), 5000)
  const year =
    type === 'owner_apartment' && kind !== 'city'
      ? intBetween(rand, 1890, 2021)
      : intBetween(rand, 1900, 2022)

  Object.assign(home, type ? { property_type: type } : {}, {
    weighted_area: area,
    ...base,
    latest_property_valuation: plot ? 0 : roundTo(value * between(rand, 0.72, 1.0), 1000),
    latest_valuation_year: pick(rand, [2022, 2023, 2024]),
    ...(plot ? {} : { building_construction_year: year }),
  })

  const roll = rand()
  const source =
    roll < 0.6 ? 'predicted' : roll < 0.87 ? 'free-market purchase' : 'non-free purchase'
  const purchase = () => {
    const date = new Date(Date.UTC(intBetween(rand, 2005, 2022), intBetween(rand, 0, 11), 1))
    home.current_purchase_date = date.toISOString().slice(0, 19)
    home.current_purchase_price = roundTo(value * between(rand, 0.55, 0.95), 5000)
  }
  if (source === 'predicted') {
    stats.source.predicted++
    if (rand() < 0.5) {
      purchase()
      home.current_transfer_type = pick(rand, [...FREE, ...NOT_FREE])
    }
    home.predicted_total_purchase_sum = value
  } else {
    purchase()
    home.current_transfer_type = pick(rand, source === 'free-market purchase' ? FREE : NOT_FREE)
    stats.source[source]++
    // The mapper falls through to the valuation here; keep it positive.
    if (!home.latest_property_valuation) home.latest_property_valuation = value
  }
  const worth =
    home.predicted_total_purchase_sum ??
    (source === 'free-market purchase'
      ? home.current_purchase_price
      : home.latest_property_valuation)

  if (plot) {
    home.loans = []
    stats.loan.none++
    return home
  }
  const pattern = weighted(rand, LOAN_PATTERNS)
  stats.loan[pattern]++
  if (pattern === 'none') {
    if (rand() < 0.5) home.loans = []
    return home
  }
  const nearlyPaid = rand() < 0.15
  const total = worth * (nearlyPaid ? between(rand, 0.02, 0.12) : between(rand, 0.15, 0.85))
  const kinds = pattern.split('+').map((k) => (k === 'bank' ? 'bank' : 'mortgage'))
  const bankPrincipal = kinds.includes('bank')
    ? Math.min(total * 0.25, between(rand, 50000, 400000))
    : 0
  const mortgages = kinds.filter((k) => k === 'mortgage').length
  home.loans = kinds.map((k, i) =>
    loan(
      rand,
      k,
      k === 'bank'
        ? mortgages
          ? bankPrincipal
          : Math.min(total, 600000)
        : (total - bankPrincipal) * (i === 0 && mortgages > 1 ? 0.65 : mortgages > 1 ? 0.35 : 1),
      nearlyPaid,
    ),
  )
  return home
}

async function main() {
  const existing = JSON.parse(await readFile(homesPath, 'utf8')).slice(0, FIXED)
  const homes = [...existing]
  const stats = {
    postcode: {},
    type: {},
    source: { predicted: 0, 'free-market purchase': 0, 'non-free purchase': 0, nothing: 0 },
    loan: Object.fromEntries(LOAN_PATTERNS.map(([p]) => [p, 0])),
  }
  const rand = mulberry32(SEED)
  let n = 1
  for (const [code, area] of Object.entries(AREAS)) {
    const tags = await overpass(code, area)
    const picks = pickAddresses(tags, mulberry32(SEED ^ Number(code)))
    if (picks.length < PER_POSTCODE) console.error(`${code}: only ${picks.length} usable addresses`)
    stats.postcode[code] = picks.length
    for (const a of picks) homes.push(makeHome(rand, a, code, area, n++, stats))
  }
  for (const h of homes.slice(FIXED))
    stats.type[h.property_type ?? '(none)'] = (stats.type[h.property_type ?? '(none)'] ?? 0) + 1

  await writeFile(homesPath, JSON.stringify(homes, null, 2) + '\n', 'utf8')
  console.log(`${homes.length} homes (${FIXED} fixed) written to ${homesPath}`)
  for (const [k, v] of Object.entries(stats)) console.log(`${k}:`, JSON.stringify(v))
}

await main()
