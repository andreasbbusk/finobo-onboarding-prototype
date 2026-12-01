/**
 * The breaking-change gate: what changed between two versions of
 * `apps/api/openapi.json` that a client cannot absorb.
 *
 * Three findings:
 *
 *  - a path (strictly, an operation) was removed — a client calling it 404s
 *  - a required response field was removed — a client reading it gets undefined
 *  - a required request field was added — a client not sending it is rejected
 *
 * Deliberately narrow. A wider rule set means waivers become routine, and a gate
 * that is waived by habit is not a gate. Everything else — a widened enum, a
 * relaxed bound, a new optional field — is a diff a reviewer reads, which is the
 * reason the document is committed in the first place.
 *
 * Advisory: the finding is always printed. Whether it fails the job is the
 * caller's decision, which is how the waiver label works.
 */

export interface OpenApiDocumentLike {
  paths?: Record<string, Record<string, unknown> | undefined>
  components?: { schemas?: Record<string, unknown> }
}

export interface BreakingChange {
  kind: 'operation-removed' | 'required-response-field-removed' | 'required-request-field-added'
  operation: string
  detail: string
}

const HTTP_METHODS = new Set([
  'get',
  'put',
  'post',
  'delete',
  'options',
  'head',
  'patch',
  'trace',
  'query',
])

interface OperationView {
  key: string
  requestRequired: Set<string>
  responseRequired: Set<string>
}

function asRecord(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null
}

/**
 * Follow a local `$ref` to its component. Only same-document refs exist here —
 * `Microsoft.AspNetCore.OpenApi` emits nothing else — and an unresolvable ref
 * yields no fields rather than throwing, so a malformed document degrades to
 * "no finding" instead of failing the gate for the wrong reason.
 */
function resolve(
  document: OpenApiDocumentLike,
  schema: unknown,
  depth = 0,
): Record<string, unknown> | null {
  const record = asRecord(schema)
  if (!record || depth > 10) return null

  const ref = record.$ref
  if (typeof ref === 'string') {
    const name = ref.startsWith('#/components/schemas/')
      ? ref.slice('#/components/schemas/'.length)
      : null
    if (!name) return null
    return resolve(document, document.components?.schemas?.[name], depth + 1)
  }
  return record
}

/** The `required` member of a schema, flattened one level through `allOf`. */
function requiredFields(document: OpenApiDocumentLike, schema: unknown, depth = 0): Set<string> {
  const resolved = resolve(document, schema, depth)
  const fields = new Set<string>()
  if (!resolved) return fields

  const required = resolved.required
  if (Array.isArray(required)) {
    for (const field of required) if (typeof field === 'string') fields.add(field)
  }

  const allOf = resolved.allOf
  if (Array.isArray(allOf) && depth < 10) {
    for (const member of allOf) {
      for (const field of requiredFields(document, member, depth + 1)) fields.add(field)
    }
  }
  return fields
}

function jsonBody(content: unknown): unknown {
  const record = asRecord(content)
  if (!record) return null
  const json = asRecord(record['application/json'])
  return json?.schema ?? null
}

/**
 * The success response, meaning the lowest 2xx. A client parses that one; the
 * error envelope is not part of what this gate compares.
 */
function successResponseSchema(operation: Record<string, unknown>): unknown {
  const responses = asRecord(operation.responses)
  if (!responses) return null
  const codes = Object.keys(responses)
    .filter((code) => /^2\d\d$/.test(code))
    .sort()
  const first = codes[0]
  if (first === undefined) return null
  return jsonBody(asRecord(responses[first])?.content)
}

function operations(document: OpenApiDocumentLike): Map<string, OperationView> {
  const views = new Map<string, OperationView>()
  for (const [path, pathItem] of Object.entries(document.paths ?? {})) {
    for (const [method, raw] of Object.entries(pathItem ?? {})) {
      if (!HTTP_METHODS.has(method.toLowerCase())) continue
      const operation = asRecord(raw)
      if (!operation) continue

      const key = `${method.toUpperCase()} ${path}`
      views.set(key, {
        key,
        requestRequired: requiredFields(
          document,
          jsonBody(asRecord(operation.requestBody)?.content),
        ),
        responseRequired: requiredFields(document, successResponseSchema(operation)),
      })
    }
  }
  return views
}

export function findBreakingChanges(
  before: OpenApiDocumentLike,
  after: OpenApiDocumentLike,
): BreakingChange[] {
  const previous = operations(before)
  const next = operations(after)
  const findings: BreakingChange[] = []

  for (const [key, was] of previous) {
    const now = next.get(key)
    if (!now) {
      findings.push({ kind: 'operation-removed', operation: key, detail: 'the operation is gone' })
      continue
    }

    for (const field of was.responseRequired) {
      if (!now.responseRequired.has(field)) {
        findings.push({
          kind: 'required-response-field-removed',
          operation: key,
          detail: `response no longer requires "${field}"`,
        })
      }
    }

    for (const field of now.requestRequired) {
      if (!was.requestRequired.has(field)) {
        findings.push({
          kind: 'required-request-field-added',
          operation: key,
          detail: `request now requires "${field}"`,
        })
      }
    }
  }

  return findings.sort((a, b) =>
    `${a.operation}${a.kind}${a.detail}` < `${b.operation}${b.kind}${b.detail}` ? -1 : 1,
  )
}

export function formatFindings(findings: BreakingChange[]): string {
  if (findings.length === 0) return 'No breaking contract change found.'
  return [
    `${findings.length} breaking contract change(s):`,
    ...findings.map((finding) => `  - [${finding.kind}] ${finding.operation}: ${finding.detail}`),
  ].join('\n')
}
