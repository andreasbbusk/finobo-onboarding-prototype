#!/usr/bin/env node
// Tops up homes.bin from OpenStreetMap Overpass (cached in scripts/.cache/overpass/).
// Existing homes stay as they are. Facts and loans are invented from a fixed random seed.
// Usage: node scripts/generate-seeded-homes.mjs
import { mkdir, readFile, rename, rm, writeFile } from 'node:fs/promises'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { gunzipSync, gzipSync } from 'node:zlib'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const homesPath = join(
  root,
  'apps/api/src/FinoboPlatform.Infrastructure/Raadtilbolig/Seed/homes.bin',
)
const cacheDir = join(root, 'scripts/.cache/overpass')
const FIXED = 5
const SEED = 20260101
const TOTAL_TARGET = 100_000
const JUTLAND_TARGET = 1_427
const JUTLAND_TARGETS_WITH_SMALL_SAMPLES = { 8361: 85, 8362: 65 }
const HOMES_PER_BLOCK = 16

// postcode: [city, south, west, north, east, kind, homes]; kind: central | premium | city | holiday
const AREAS = {
  1360: ['København K', 55.675, 12.565, 55.695, 12.6, 'central', 40],
  2000: ['Frederiksberg', 55.665, 12.49, 55.69, 12.54, 'central', 40],
  2500: ['Valby', 55.65, 12.46, 55.68, 12.53, 'premium', 40],
  2800: ['Kongens Lyngby', 55.75, 12.48, 55.8, 12.54, 'premium', 40],
  2900: ['Hellerup', 55.72, 12.52, 55.75, 12.59, 'premium', 40],
  8000: ['Aarhus C', 56.13, 10.17, 56.19, 10.25, 'central', 120],
  8200: ['Aarhus N', 56.17, 10.13, 56.22, 10.24, 'premium', 120],
  8210: ['Aarhus V', 56.1, 10.05, 56.17, 10.18, 'premium', 120],
  5000: ['Odense C', 55.38, 10.36, 55.42, 10.42, 'central', 40],
  9000: ['Aalborg', 57.02, 9.88, 57.07, 9.96, 'central', 40],
  6700: ['Esbjerg', 55.45, 8.4, 55.5, 8.48, 'city', 40],
  8900: ['Randers C', 56.44, 10.0, 56.48, 10.07, 'city', 40],
  6000: ['Kolding', 55.47, 9.44, 55.52, 9.51, 'city', 40],
  8700: ['Horsens', 55.84, 9.82, 55.88, 9.89, 'city', 40],
  7100: ['Vejle', 55.68, 9.5, 55.74, 9.59, 'city', 40],
  4000: ['Roskilde', 55.62, 12.05, 55.67, 12.11, 'city', 40],
  7400: ['Herning', 56.11, 8.94, 56.17, 9.02, 'city', 40],
  8600: ['Silkeborg', 56.14, 9.5, 56.2, 9.59, 'city', 50],
  4700: ['Næstved', 55.2, 11.73, 55.26, 11.79, 'city', 40],
  8800: ['Viborg', 56.42, 9.37, 56.48, 9.44, 'city', 40],
  4600: ['Køge', 55.43, 12.16, 55.48, 12.22, 'city', 40],
  3400: ['Hillerød', 55.9, 12.28, 55.95, 12.34, 'city', 40],
  5700: ['Svendborg', 55.03, 10.58, 55.09, 10.65, 'city', 40],
  9990: ['Skagen', 57.7, 10.56, 57.75, 10.62, 'holiday', 40],
  3100: ['Hornbæk', 56.07, 12.43, 56.11, 12.49, 'holiday', 40],
  6857: ['Blåvand', 55.53, 8.07, 55.58, 8.15, 'holiday', 40],
  2100: ['København Ø', 55.69, 12.56, 55.72, 12.6, 'central', 40],
  2200: ['København N', 55.69, 12.53, 55.71, 12.57, 'central', 40],
  2300: ['København S', 55.63, 12.58, 55.67, 12.66, 'central', 40],
  2600: ['Glostrup', 55.65, 12.37, 55.69, 12.42, 'city', 40],
  2610: ['Rødovre', 55.67, 12.43, 55.7, 12.47, 'city', 40],
  2620: ['Albertslund', 55.64, 12.33, 55.68, 12.38, 'city', 40],
  2630: ['Taastrup', 55.63, 12.26, 55.67, 12.32, 'city', 40],
  2650: ['Hvidovre', 55.62, 12.44, 55.66, 12.49, 'city', 40],
  2730: ['Herlev', 55.71, 12.42, 55.74, 12.46, 'city', 40],
  2750: ['Ballerup', 55.72, 12.34, 55.75, 12.4, 'city', 40],
  2770: ['Kastrup', 55.62, 12.62, 55.66, 12.68, 'city', 40],
  2820: ['Gentofte', 55.73, 12.52, 55.76, 12.56, 'premium', 40],
  2840: ['Holte', 55.8, 12.44, 55.84, 12.5, 'premium', 40],
  2970: ['Hørsholm', 55.86, 12.46, 55.9, 12.52, 'premium', 40],
  3000: ['Helsingør', 56.02, 12.57, 56.06, 12.62, 'city', 40],
  3460: ['Birkerød', 55.82, 12.4, 55.86, 12.46, 'premium', 40],
  4100: ['Ringsted', 55.43, 11.77, 55.47, 11.83, 'city', 40],
  4200: ['Slagelse', 55.39, 11.33, 55.42, 11.38, 'city', 40],
  4300: ['Holbæk', 55.7, 11.69, 55.74, 11.75, 'city', 40],
  4800: ['Nykøbing F', 54.75, 11.85, 54.79, 11.9, 'city', 40],
  5200: ['Odense V', 55.37, 10.3, 55.41, 10.36, 'city', 40],
  5230: ['Odense M', 55.35, 10.36, 55.39, 10.43, 'city', 40],
  6100: ['Haderslev', 55.23, 9.46, 55.27, 9.51, 'city', 40],
  6200: ['Aabenraa', 55.03, 9.4, 55.07, 9.45, 'city', 40],
  6400: ['Sønderborg', 54.9, 9.77, 54.94, 9.82, 'city', 40],
  7000: ['Fredericia', 55.55, 9.72, 55.59, 9.77, 'city', 40],
  7500: ['Holstebro', 56.34, 8.6, 56.38, 8.65, 'city', 40],
  7800: ['Skive', 56.55, 9.01, 56.58, 9.06, 'city', 40],
  8240: ['Risskov', 56.18, 10.2, 56.23, 10.28, 'premium', 120],
  8260: ['Viby J', 56.08, 10.12, 56.14, 10.2, 'city', 120],
  8270: ['Højbjerg', 56.05, 10.17, 56.12, 10.25, 'premium', 120],
  9200: ['Aalborg SV', 57.0, 9.82, 57.04, 9.89, 'city', 40],
  9400: ['Nørresundby', 57.05, 9.9, 57.08, 9.95, 'city', 40],
  9800: ['Hjørring', 57.44, 9.97, 57.48, 10.02, 'city', 40],
  4583: ['Sjællands Odde', 55.93, 11.3, 56.0, 11.42, 'holiday', 40],
  6960: ['Hvide Sande', 56.0, 8.1, 56.03, 8.15, 'holiday', 40],
  9480: ['Løkken', 57.35, 9.69, 57.39, 9.74, 'holiday', 40],
  8220: ['Brabrand', 56.13, 10.08, 56.17, 10.15, 'city', 120],
  8230: ['Åbyhøj', 56.13, 10.12, 56.17, 10.18, 'city', 120],
  8250: ['Egå', 56.2, 10.23, 56.24, 10.29, 'city', 50],
  8310: ['Tranbjerg J', 56.07, 10.09, 56.11, 10.15, 'city', 50],
  8320: ['Mårslet', 56.04, 10.14, 56.08, 10.2, 'city', 50],
  8330: ['Beder', 56.03, 10.19, 56.07, 10.25, 'city', 50],
  8340: ['Malling', 55.99, 10.14, 56.04, 10.22, 'city', 50],
  8355: ['Solbjerg', 56.02, 10.03, 56.07, 10.1, 'city', 50],
  8361: ['Hasselager', 56.04, 10.05, 56.09, 10.12, 'city', 50],
  8362: ['Hørning', 56.05, 9.95, 56.09, 10.01, 'city', 50],
  8370: ['Hadsten', 56.31, 10.03, 56.35, 10.09, 'city', 50],
  8380: ['Trige', 56.24, 10.09, 56.29, 10.16, 'city', 50],
  8381: ['Tilst', 56.18, 10.08, 56.23, 10.14, 'city', 50],
  8382: ['Hinnerup', 56.26, 10.03, 56.31, 10.09, 'city', 50],
  8462: ['Harlev J', 56.11, 9.93, 56.18, 10.05, 'city', 50],
  8464: ['Galten', 56.13, 9.88, 56.18, 9.96, 'city', 50],
  8471: ['Sabro', 56.2, 9.98, 56.25, 10.06, 'city', 50],
  8520: ['Lystrup', 56.22, 10.2, 56.27, 10.26, 'city', 50],
  8530: ['Hjortshøj', 56.24, 10.23, 56.29, 10.29, 'city', 50],
  8541: ['Skødstrup', 56.25, 10.27, 56.3, 10.34, 'city', 50],
  8660: ['Skanderborg', 56.02, 9.89, 56.07, 9.96, 'city', 50],
  8300: ['Odder', 55.95, 10.12, 56, 10.19, 'city', 50],
  8680: ['Ry', 56.07, 9.74, 56.12, 9.81, 'city', 50],
  8450: ['Hammel', 56.24, 9.84, 56.29, 9.91, 'city', 50],
  8400: ['Ebeltoft', 56.17, 10.62, 56.23, 10.7, 'city', 40],
  8410: ['Rønde', 56.27, 10.43, 56.32, 10.5, 'city', 40],
  8500: ['Grenaa', 56.38, 10.85, 56.43, 10.93, 'city', 40],
  8920: ['Randers NV', 56.45, 9.95, 56.5, 10.03, 'city', 40],
  8930: ['Randers NØ', 56.46, 10.03, 56.52, 10.15, 'city', 40],
  8960: ['Randers SØ', 56.38, 10.03, 56.45, 10.15, 'city', 40],
  8850: ['Bjerringbro', 56.36, 9.63, 56.41, 9.7, 'city', 40],
  7430: ['Ikast', 56.12, 9.12, 56.17, 9.19, 'city', 40],
  7330: ['Brande', 55.92, 9.09, 55.97, 9.16, 'city', 40],
  8722: ['Hedensted', 55.75, 9.67, 55.8, 9.74, 'city', 40],
  8740: ['Brædstrup', 55.95, 9.59, 56, 9.66, 'city', 40],
  7300: ['Jelling', 55.74, 9.39, 55.78, 9.46, 'city', 40],
  6600: ['Vejen', 55.46, 9.12, 55.51, 9.19, 'city', 40],
  6800: ['Varde', 55.6, 8.45, 55.65, 8.52, 'city', 40],
  7600: ['Struer', 56.47, 8.56, 56.52, 8.63, 'city', 40],
  7700: ['Thisted', 56.93, 8.66, 56.98, 8.73, 'city', 40],
  9500: ['Hobro', 56.62, 9.76, 56.67, 9.83, 'city', 40],
  9700: ['Brønderslev', 57.25, 9.91, 57.3, 9.98, 'city', 40],
  9900: ['Frederikshavn', 57.42, 10.5, 57.47, 10.58, 'city', 40],
}

// The fixed homes' streets must stay unique substrings for the address search tests.
const FIXED_STREETS = /testvej|flyttevej|lånevej|fribovej|ukendtvej/i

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

function pickAddresses(tags, rand, count, taken) {
  const seen = new Set(taken)
  const all = tags
    .filter(
      (t) =>
        /^[1-9]\d{0,2}[A-Z]?$/.test(t['addr:housenumber']) &&
        /^[\p{L}][\p{L} .'-]*$/u.test(t['addr:street']) &&
        !FIXED_STREETS.test(t['addr:street']),
    )
    .map((t) => ({ street: t['addr:street'], no: t['addr:housenumber'], city: t['addr:city'] }))
    .filter((a) => {
      const key = slugify(`${a.street} ${a.no}`)
      return !seen.has(key) && seen.add(key)
    })
    .sort((a, b) => `${a.street} ${a.no}`.localeCompare(`${b.street} ${b.no}`, 'da'))
  // Fisher-Yates with the seeded PRNG, then one per street first and the rest after.
  for (let i = all.length - 1; i > 0; i--) {
    const j = Math.floor(rand() * (i + 1))
    ;[all[i], all[j]] = [all[j], all[i]]
  }
  const streets = new Set()
  const firsts = []
  const rest = []
  for (const address of all) {
    if (streets.has(address.street)) rest.push(address)
    else firsts.push(address)
    streets.add(address.street)
  }
  return firsts.concat(rest).slice(0, count)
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
    ['housing_cooperative', 40],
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
const HOLIDAY_SQM = {
  9990: [42000, 65000],
  3100: [45000, 65000],
  6857: [25000, 45000],
  4583: [25000, 42000],
  6960: [25000, 40000],
  9480: [28000, 45000],
}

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
// [legal name, CVR, weight]; CVRs are the ones in hubspot_banks.sql, so the app suggests the bank.
const LISTED_BANKS = [
  ['DANSKE BANK A/S', 61126228, 24],
  ['Jyske Bank A/S', 17616617, 14],
  ['Nordea Bank Abp, filial af Nordea Bank Abp, Finland', 25992180, 14],
  ['Nykredit Bank A/S', 10519608, 10],
  ['Spar Nord Bank A/S', 13737584, 8],
  ['AL Sydbank A/S', 12626509, 8],
  ['Sparekassen Danmark', 64806815, 3],
  ['Sparekassen Kronjylland', 17912828, 2],
  ['Sparekassen Sjælland-Fyn A/S', 36532130, 3],
  ['Ringkjøbing Landbobank A/S', 37536814, 3],
  ['Lån & Spar Bank A/S', 13538530, 2],
  ['Coop Bank A/S', 34887969, 2],
  ['Fynske Bank A/S', 25802888, 1],
  ['Sparekassen Thy', 24255816, 1],
  ['Middelfart Sparekasse', 24744817, 1],
  ['Skjern Bank A/S', 45801012, 1],
  ['Djurslands Bank A/S', 40713816, 1],
  ['Lollands Bank A/S', 36684828, 1],
  ['Møns Bank A/S', 65746018, 1],
  ['Danske Andelskassers Bank A/S', 31843219, 1],
]
// Not in the list: the app has nothing to suggest.
const UNLISTED_BANKS = [
  ['Arbejdernes Landsbank A/S', 31467711],
  ['Handelsbanken, filial af Svenska Handelsbanken AB', 31928078],
  ['Basisbank A/S'],
]
const listedBank = (rand) => {
  const [lender, vat] = weighted(
    rand,
    LISTED_BANKS.map((b) => [b, b[2]]),
  )
  return [lender, vat]
}
const FREE = ['normal_free_market', 'Almindelig fri handel', 'partial_normal_free_market']
const NOT_FREE = ['family_transfer', 'Familieoverdragelse']

function loan(rand, kind, principal, nearlyPaid, matches) {
  const mortgage = kind === 'mortgage'
  const variant = pick(rand, Object.keys(mortgage ? MORTGAGE_VARIANTS : BANK_VARIANTS))
  const [lo, hi] = (mortgage ? MORTGAGE_VARIANTS : BANK_VARIANTS)[variant]
  const [lender, vat] = mortgage
    ? pick(rand, MORTGAGE_LENDERS)
    : matches
      ? listedBank(rand)
      : pick(rand, UNLISTED_BANKS)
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
  if (mortgage && matches) out.registration_submitter_vat = listedBank(rand)[1]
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

function makeHome(rand, a, postcode, [city, , , , , kind], propertyId, stats, withLoans) {
  const home = {
    address: `${a.street} ${a.no}, ${postcode} ${a.city || city}`,
    address_slug: '',
    property_id: propertyId,
  }
  home.address_slug = slugify(home.address)
  const city_ = a.city || city
  const base = { postal_code: String(postcode), city: city_ }

  if (rand() < 0.05 && !withLoans) {
    stats.source.nothing++
    stats.loan.none++
    return { ...home, ...base }
  }

  const types = TYPE_WEIGHTS[kind]
  const type = weighted(rand, withLoans ? types.filter(([type]) => type !== 'plot') : types)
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
  const pattern = weighted(rand, withLoans ? LOAN_PATTERNS.slice(1) : LOAN_PATTERNS)
  stats.loan[pattern]++
  if (pattern === 'none') {
    if (rand() < 0.5) home.loans = []
    return home
  }
  const nearlyPaid = rand() < 0.15
  const matches = rand() >= 0.15 // ~15% of homes with loans match no listed bank
  stats.bankMatch[matches ? 'listed' : 'unlisted']++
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
      matches,
    ),
  )
  return home
}

function packHomes(homes) {
  const index = []
  const blocks = []
  let blockOffset = 0
  for (let i = 0; i < homes.length; i += HOMES_PER_BLOCK) {
    const records = []
    let offset = 0
    for (const home of homes.slice(i, i + HOMES_PER_BLOCK)) {
      const record = Buffer.from(JSON.stringify(home) + '\n')
      index.push(
        JSON.stringify([
          home.address,
          home.address_slug,
          home.property_id,
          blockOffset,
          offset,
          record.length - 1,
        ]),
      )
      records.push(record)
      offset += record.length
    }

    const block = gzipSync(Buffer.concat(records), { level: 9 })
    blocks.push(block)
    blockOffset += block.length
  }

  // The header stores the compressed index length. The property offsets start after the index.
  const compressedIndex = gzipSync(index.join('\n'), { level: 9 })
  const header = Buffer.alloc(8)
  header.writeUInt32LE(compressedIndex.length)
  header.writeUInt32LE(index.length, 4)
  return Buffer.concat([header, compressedIndex, ...blocks])
}

async function main() {
  const catalog = await readFile(homesPath)
  const records = gunzipSync(catalog.subarray(8 + catalog.readUInt32LE())).toString('utf8')
  const homes = records
    .trimEnd()
    .split('\n')
    .map((record) => JSON.parse(record))
  const stats = {
    postcode: {},
    type: {},
    source: { predicted: 0, 'free-market purchase': 0, 'non-free purchase': 0, nothing: 0 },
    bankMatch: { listed: 0, unlisted: 0 },
    loan: Object.fromEntries(LOAN_PATTERNS.map(([p]) => [p, 0])),
  }
  const byPostcode = Map.groupBy(homes.slice(FIXED), (h) => h.postal_code)
  const slugs = new Set(homes.map((h) => h.address_slug))
  let propertyId = homes.reduce((max, h) => Math.max(max, h.property_id), 200000000) + 1
  for (const [code, area] of Object.entries(AREAS)) {
    const mine = byPostcode.get(code) ?? []
    const inJutland = Number(code) >= 6000
    const target = inJutland
      ? (JUTLAND_TARGETS_WITH_SMALL_SAMPLES[code] ?? JUTLAND_TARGET)
      : area[6]
    const need = Math.min(target - mine.length, TOTAL_TARGET - homes.length)
    if (need > 0) {
      const taken = new Set(mine.map((h) => slugify(h.address.split(',')[0])))
      const tags = await overpass(code, area)
      const picks = pickAddresses(tags, mulberry32(SEED ^ Number(code)), need, taken)
      if (picks.length < need)
        throw new Error(`${code}: only ${picks.length} of ${need} additional usable addresses`)
      const rand = mulberry32(SEED ^ Number(code) ^ 0x5bd1e995)
      for (const a of picks) {
        const home = makeHome(rand, a, code, area, propertyId++, stats, inJutland)
        if (slugs.has(home.address_slug))
          throw new Error(`Duplicate address slug: ${home.address_slug}`)
        slugs.add(home.address_slug)
        homes.push(home)
        mine.push(home)
      }
    }
    stats.postcode[code] = mine.length
  }
  for (const h of homes.slice(FIXED))
    stats.type[h.property_type ?? '(none)'] = (stats.type[h.property_type ?? '(none)'] ?? 0) + 1

  if (homes.length < TOTAL_TARGET) throw new Error(`Only ${homes.length} of ${TOTAL_TARGET} homes`)

  const temporary = `${homesPath}.${process.pid}.tmp`
  try {
    await writeFile(temporary, packHomes(homes))
    await rename(temporary, homesPath)
  } finally {
    await rm(temporary, { force: true })
  }
  console.log(`${homes.length} homes (${FIXED} fixed) written to ${homesPath}`)
  for (const [k, v] of Object.entries(stats)) console.log(`${k}:`, JSON.stringify(v))
}

await main()
