import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

import { describe, expect, it } from 'vitest'

import {
  collectRouteConstants,
  renderRouteModule,
  toClientPathShape,
  toConstantName,
  type RouteSourceDocument,
} from './emit-route-constants'

const packageRoot = join(dirname(fileURLToPath(import.meta.url)), '..')

/**
 * A synthetic document describing no real endpoint. It was written when
 * `apps/api/openapi.json` had one endpoint and no parameterized path; the real
 * document now has 37 and one, so what the fixture still adds is the shape it does
 * not have — a path carrying more than one parameter.
 */
const fixture = JSON.parse(
  readFileSync(join(packageRoot, '__fixtures__', 'contract-shapes.openapi.json'), 'utf8'),
) as RouteSourceDocument

const application = JSON.parse(
  readFileSync(join(packageRoot, '..', '..', 'apps', 'api', 'openapi.json'), 'utf8'),
) as RouteSourceDocument

describe('toClientPathShape', () => {
  it('rewrites an OpenAPI path parameter to the shape apps/web builds URLs with', () => {
    expect(toClientPathShape('/person/consents/{type}')).toBe('/person/consents/:type')
  })

  it('rewrites every parameter in a multi-parameter path', () => {
    expect(toClientPathShape('/a/{id}/b/{slot}')).toBe('/a/:id/b/:slot')
  })

  it('leaves a path with no parameter untouched', () => {
    expect(toClientPathShape('/health')).toBe('/health')
  })
})

describe('toConstantName', () => {
  it.each([
    ['getHealth', 'GET_HEALTH_ROUTE'],
    ['updateConsent', 'UPDATE_CONSENT_ROUTE'],
    ['me', 'ME_ROUTE'],
    ['acceptEconomicCheck', 'ACCEPT_ECONOMIC_CHECK_ROUTE'],
    ['calculateRefinancing', 'CALCULATE_REFINANCING_ROUTE'],
  ])('turns %s into %s', (operationId, expected) => {
    expect(toConstantName(operationId)).toBe(expected)
  })

  it('keeps an acronym boundary readable', () => {
    expect(toConstantName('sendOTPCode')).toBe('SEND_OTP_CODE_ROUTE')
  })
})

describe('collectRouteConstants', () => {
  it('emits one constant per operation, with the parameterized path rewritten', () => {
    expect(collectRouteConstants(fixture)).toEqual([
      { name: 'CREATE_FIXTURE_INLINE_ROUTE', path: '/fixture/inline' },
      { name: 'CREATE_FIXTURE_PARENT_ROUTE', path: '/fixture/parents' },
      { name: 'CREATE_FIXTURE_SHAPE_ROUTE', path: '/fixture/shapes' },
      { name: 'GET_FIXTURE_ATTACHMENT_ROUTE', path: '/fixture/scalars/:id/attachments/:slot' },
      { name: 'GET_FIXTURE_PARENTS_ROUTE', path: '/fixture/parents' },
      { name: 'UPDATE_CONSENT_ROUTE', path: '/person/consents/:type' },
    ])
  })

  it('gives two methods on one path two constants', () => {
    const names = collectRouteConstants(fixture)
      .filter((constant) => constant.path === '/fixture/parents')
      .map((constant) => constant.name)
    expect(names).toEqual(['CREATE_FIXTURE_PARENT_ROUTE', 'GET_FIXTURE_PARENTS_ROUTE'])
  })

  // The real document, so the constants apps/web imports are pinned by name and by
  // path rather than only by the emitter's behaviour on a fixture. `:type` is the
  // rewrite in the one place it matters.
  it('reads the application document', () => {
    expect(collectRouteConstants(application)).toEqual([
      { name: 'ACCEPT_ECONOMIC_CHECK_ROUTE', path: '/onboarding/economic-check' },
      { name: 'BOOK_MEETING_ROUTE', path: '/meetings/book' },
      { name: 'CALCULATE_REFINANCING_ROUTE', path: '/onboarding/calculate' },
      { name: 'ENRICH_ADDRESS_ROUTE', path: '/address/enrich' },
      { name: 'ESTIMATE_FIXED_EXPENSES_ROUTE', path: '/onboarding/fixed-expenses-estimate' },
      { name: 'GET_HEALTH_ROUTE', path: '/health' },
      { name: 'GET_MEETING_SLOTS_ROUTE', path: '/meetings/slots' },
      { name: 'LIST_BANKS_ROUTE', path: '/onboarding/banks' },
      { name: 'SEARCH_ADDRESS_ROUTE', path: '/address/search' },
      { name: 'SEND_OTP_ROUTE', path: '/otp/send' },
      { name: 'SUBMIT_LEAD_ROUTE', path: '/onboarding/lead' },
      { name: 'VERIFY_OTP_ROUTE', path: '/otp/verify' },
    ])
  })

  it('ignores a non-operation key on the path item', () => {
    const document: RouteSourceDocument = {
      paths: {
        '/x': {
          get: { operationId: 'getX' },
          parameters: [{ name: 'q', in: 'query' }],
          summary: 'not an operation',
        },
      },
    }
    expect(collectRouteConstants(document)).toEqual([{ name: 'GET_X_ROUTE', path: '/x' }])
  })

  it('refuses an operation with no operationId rather than emitting a guess', () => {
    const document: RouteSourceDocument = { paths: { '/x': { get: {} } } }
    expect(() => collectRouteConstants(document)).toThrow(/GET \/x has no operationId/)
  })

  it('refuses two operations that would emit the same constant', () => {
    const document: RouteSourceDocument = {
      paths: {
        '/a': { get: { operationId: 'getThing' } },
        '/b': { get: { operationId: 'get_thing' } },
      },
    }
    expect(() => collectRouteConstants(document)).toThrow(/both emit GET_THING_ROUTE/)
  })

  it('refuses a duplicated operationId', () => {
    const document: RouteSourceDocument = {
      paths: {
        '/a': { get: { operationId: 'thing' } },
        '/b': { get: { operationId: 'thing' } },
      },
    }
    expect(() => collectRouteConstants(document)).toThrow(/used more than once/)
  })
})

describe('renderRouteModule', () => {
  it('emits a module with no imports, so a route can be read without the client', () => {
    const module = renderRouteModule(fixture, 'fixture')
    expect(module).not.toMatch(/^\s*import\b/m)
    expect(module).toContain("export const UPDATE_CONSENT_ROUTE = '/person/consents/:type'")
  })

  it('is byte-stable across runs over the same document', () => {
    expect(renderRouteModule(fixture, 'fixture')).toBe(renderRouteModule(fixture, 'fixture'))
  })

  it('orders constants by name, so a reordered document emits the same bytes', () => {
    const reversed: RouteSourceDocument = {
      paths: Object.fromEntries(Object.entries(fixture.paths ?? {}).reverse()),
    }
    expect(renderRouteModule(reversed, 'fixture')).toBe(renderRouteModule(fixture, 'fixture'))
  })
})
