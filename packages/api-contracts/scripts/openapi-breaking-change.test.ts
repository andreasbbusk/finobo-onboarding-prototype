import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

import { describe, expect, it } from 'vitest'

import {
  findBreakingChanges,
  formatFindings,
  type OpenApiDocumentLike,
} from './openapi-breaking-change'

const packageRoot = join(dirname(fileURLToPath(import.meta.url)), '..')

const application = JSON.parse(
  readFileSync(join(packageRoot, '..', '..', 'apps', 'api', 'openapi.json'), 'utf8'),
) as OpenApiDocumentLike

/** Deep clone so a case can mutate its copy without reaching the next one. */
const clone = <T>(value: T): T => JSON.parse(JSON.stringify(value)) as T

function withOperation(overrides: {
  request?: { required?: string[]; properties?: Record<string, unknown> }
  response?: { required?: string[]; properties?: Record<string, unknown> }
}): OpenApiDocumentLike {
  return {
    paths: {
      '/thing': {
        post: {
          operationId: 'createThing',
          ...(overrides.request
            ? {
                requestBody: {
                  content: {
                    'application/json': {
                      schema: { type: 'object', ...overrides.request },
                    },
                  },
                },
              }
            : {}),
          responses: {
            '200': {
              content: {
                'application/json': {
                  schema: { type: 'object', ...(overrides.response ?? {}) },
                },
              },
            },
          },
        },
      },
    },
  }
}

describe('findBreakingChanges', () => {
  it('finds nothing when the document is unchanged', () => {
    expect(findBreakingChanges(application, clone(application))).toEqual([])
  })

  it('reports a removed operation', () => {
    const after = clone(application)
    delete after.paths?.['/health']
    expect(findBreakingChanges(application, after)).toEqual([
      { kind: 'operation-removed', operation: 'GET /health', detail: 'the operation is gone' },
    ])
  })

  it('reports a removed operation when only the method is gone', () => {
    const before = withOperation({ response: { required: ['id'] } })
    const after: OpenApiDocumentLike = { paths: { '/thing': {} } }
    expect(findBreakingChanges(before, after).map((f) => f.kind)).toEqual(['operation-removed'])
  })

  it('reports a required response field that was removed', () => {
    const before = withOperation({ response: { required: ['id', 'status'] } })
    const after = withOperation({ response: { required: ['id'] } })
    expect(findBreakingChanges(before, after)).toEqual([
      {
        kind: 'required-response-field-removed',
        operation: 'POST /thing',
        detail: 'response no longer requires "status"',
      },
    ])
  })

  it('reports a required request field that was added', () => {
    const before = withOperation({ request: { required: ['a'] }, response: {} })
    const after = withOperation({ request: { required: ['a', 'b'] }, response: {} })
    expect(findBreakingChanges(before, after)).toEqual([
      {
        kind: 'required-request-field-added',
        operation: 'POST /thing',
        detail: 'request now requires "b"',
      },
    ])
  })

  it('does not report a new optional request field or a new required response field', () => {
    const before = withOperation({ request: { required: ['a'] }, response: { required: ['x'] } })
    const after = withOperation({
      request: { required: ['a'], properties: { b: { type: 'string' } } },
      response: { required: ['x', 'y'] },
    })
    expect(findBreakingChanges(before, after)).toEqual([])
  })

  it('does not report a new operation', () => {
    const after = clone(application)
    after.paths = { ...after.paths, '/new': { get: { operationId: 'getNew', responses: {} } } }
    expect(findBreakingChanges(application, after)).toEqual([])
  })

  // CI hands the detector an empty document when the pull request's base
  // predates apps/api/openapi.json, which is true of the branch that introduces
  // it. The direction has to be the harmless one: an empty base is "everything
  // is new", never "everything was removed".
  it('reads an empty base as everything being new, which is what CI substitutes', () => {
    expect(findBreakingChanges({}, application)).toEqual([])
  })

  it('still reports removals in the other direction, so the empty base is not inert', () => {
    const removed = 'the operation is gone'
    expect(findBreakingChanges(application, {})).toEqual([
      { kind: 'operation-removed', operation: 'DELETE /household/invite', detail: removed },
      { kind: 'operation-removed', operation: 'GET /address/search', detail: removed },
      { kind: 'operation-removed', operation: 'GET /auth/me', detail: removed },
      { kind: 'operation-removed', operation: 'GET /dashboard', detail: removed },
      { kind: 'operation-removed', operation: 'GET /health', detail: removed },
      { kind: 'operation-removed', operation: 'GET /household/invite', detail: removed },
      { kind: 'operation-removed', operation: 'GET /household', detail: removed },
      { kind: 'operation-removed', operation: 'GET /meetings/slots', detail: removed },
      { kind: 'operation-removed', operation: 'GET /onboarding/banks', detail: removed },
      { kind: 'operation-removed', operation: 'GET /onboarding/result', detail: removed },
      { kind: 'operation-removed', operation: 'GET /person/consents', detail: removed },
      { kind: 'operation-removed', operation: 'GET /person/{id}/economy/history', detail: removed },
      { kind: 'operation-removed', operation: 'GET /person/{id}/economy', detail: removed },
      { kind: 'operation-removed', operation: 'GET /person', detail: removed },
      { kind: 'operation-removed', operation: 'PATCH /auth/email', detail: removed },
      { kind: 'operation-removed', operation: 'PATCH /auth/password', detail: removed },
      { kind: 'operation-removed', operation: 'PATCH /auth/phone', detail: removed },
      { kind: 'operation-removed', operation: 'PATCH /person/{id}', detail: removed },
      { kind: 'operation-removed', operation: 'PATCH /person', detail: removed },
      { kind: 'operation-removed', operation: 'POST /address/enrich', detail: removed },
      {
        kind: 'operation-removed',
        operation: 'POST /auth/email/confirm-current',
        detail: removed,
      },
      { kind: 'operation-removed', operation: 'POST /auth/email/confirm', detail: removed },
      {
        kind: 'operation-removed',
        operation: 'POST /auth/forgot-password/confirm',
        detail: removed,
      },
      { kind: 'operation-removed', operation: 'POST /auth/forgot-password', detail: removed },
      { kind: 'operation-removed', operation: 'POST /auth/login', detail: removed },
      { kind: 'operation-removed', operation: 'POST /auth/phone/confirm', detail: removed },
      { kind: 'operation-removed', operation: 'POST /auth/refresh', detail: removed },
      { kind: 'operation-removed', operation: 'POST /auth/signout/all', detail: removed },
      { kind: 'operation-removed', operation: 'POST /auth/signup/confirm', detail: removed },
      { kind: 'operation-removed', operation: 'POST /auth/signup/invite', detail: removed },
      { kind: 'operation-removed', operation: 'POST /auth/signup', detail: removed },
      { kind: 'operation-removed', operation: 'POST /auth/verify-email', detail: removed },
      { kind: 'operation-removed', operation: 'POST /calculators/refinancing', detail: removed },
      { kind: 'operation-removed', operation: 'POST /household/invite/accept', detail: removed },
      { kind: 'operation-removed', operation: 'POST /household/invite', detail: removed },
      { kind: 'operation-removed', operation: 'POST /household/leave', detail: removed },
      { kind: 'operation-removed', operation: 'POST /household/link', detail: removed },
      { kind: 'operation-removed', operation: 'POST /household/unlink', detail: removed },
      { kind: 'operation-removed', operation: 'POST /meetings/book', detail: removed },
      { kind: 'operation-removed', operation: 'POST /onboarding/calculate', detail: removed },
      { kind: 'operation-removed', operation: 'POST /onboarding/confirm-account', detail: removed },
      { kind: 'operation-removed', operation: 'POST /onboarding/create-account', detail: removed },
      { kind: 'operation-removed', operation: 'POST /onboarding/economic-check', detail: removed },
      {
        kind: 'operation-removed',
        operation: 'POST /onboarding/fixed-expenses-estimate',
        detail: removed,
      },
      { kind: 'operation-removed', operation: 'POST /onboarding/lead', detail: removed },
      { kind: 'operation-removed', operation: 'POST /otp/send', detail: removed },
      { kind: 'operation-removed', operation: 'POST /otp/verify', detail: removed },
      { kind: 'operation-removed', operation: 'PUT /person/consents/{type}', detail: removed },
    ])
  })

  it('follows a $ref into components, which is where every real response lives', () => {
    const before = clone(application)
    const after = clone(application)
    const schema = after.components?.schemas?.HealthResponse as { required?: string[] }
    delete schema.required
    expect(findBreakingChanges(before, after)).toEqual([
      {
        kind: 'required-response-field-removed',
        operation: 'GET /health',
        detail: 'response no longer requires "status"',
      },
    ])
  })

  it('flattens allOf when collecting required fields', () => {
    const document = (required: string[]): OpenApiDocumentLike => ({
      paths: {
        '/thing': {
          get: {
            operationId: 'getThing',
            responses: {
              '200': {
                content: {
                  'application/json': {
                    schema: { allOf: [{ required }, { required: ['base'] }] },
                  },
                },
              },
            },
          },
        },
      },
    })
    expect(findBreakingChanges(document(['a']), document([]))).toEqual([
      {
        kind: 'required-response-field-removed',
        operation: 'GET /thing',
        detail: 'response no longer requires "a"',
      },
    ])
  })

  it('compares the lowest 2xx, so a 204 beside a 200 does not shift the comparison', () => {
    const before = withOperation({ response: { required: ['id'] } })
    const after = clone(before)
    const operation = after.paths?.['/thing']?.post as { responses: Record<string, unknown> }
    operation.responses['204'] = { description: 'No Content' }
    expect(findBreakingChanges(before, after)).toEqual([])
  })
})

describe('formatFindings', () => {
  it('says so plainly when there is nothing', () => {
    expect(formatFindings([])).toBe('No breaking contract change found.')
  })

  it('names the kind and the operation', () => {
    expect(
      formatFindings([
        { kind: 'operation-removed', operation: 'GET /health', detail: 'the operation is gone' },
      ]),
    ).toContain('[operation-removed] GET /health: the operation is gone')
  })
})
