/** The Raadtilbolig half of the fake: token, autocomplete and property, all from `homes/`. */
import { HOMES, type Home } from './homes/index.ts'
import type { FakeResponse } from './response.ts'

const HOME_LIST: readonly Home[] = Object.values(HOMES)

function normalise(text: string): string {
  return text.toLowerCase().replace(/\s+/g, ' ').trim()
}

/** `POST oauth2/token`. The API caches the token for `expires_in`. */
export function issueToken(): FakeResponse {
  return { status: 200, body: { access_token: 'e2e-raadtilbolig-token', expires_in: 3600 } }
}

/** `GET v3/autocomplete/{query}`: a row per home whose address contains the text; none is a 404. */
export function autocomplete(encodedQuery: string): FakeResponse {
  const query = normalise(decodeURIComponent(encodedQuery))
  const rows = HOME_LIST.filter((home) => normalise(home.address).includes(query)).map((home) => ({
    query: home.address,
    address: { slug: home.address_slug, property_id: home.property_id },
  }))
  return rows.length > 0 ? { status: 200, body: rows } : { status: 404 }
}

/** `GET v3/bolig/{slug}`: the home with that slug, its `housingStatus` where it has one, or a 404. */
export function housing(slug: string): FakeResponse {
  const home = HOME_LIST.find((home) => home.address_slug === decodeURIComponent(slug))
  if (!home) return { status: 404 }
  const { housingStatus, loans = [], ...property } = home
  if (housingStatus) return { status: housingStatus }
  // The API takes loans only from a matched answer's own property record.
  return {
    status: 200,
    body: {
      address_link_status: 'matched',
      property,
      property_candidates: [],
      selected_registry_uuid: null,
      registry_objects: [
        {
          registry_uuid: '00000000-0000-4000-8000-000000000001',
          registry_kind: 'property',
          registrations: [],
          loans,
        },
      ],
    },
  }
}
