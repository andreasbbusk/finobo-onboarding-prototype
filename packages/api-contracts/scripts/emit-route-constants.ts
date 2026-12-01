/**
 * Decision N11: the `*_ROUTE` constants are derived from `apps/api/openapi.json`
 * rather than hand-maintained, because orval emits URL builder functions
 * (`getUpdateConsentUrl(type)`) and no constants.
 *
 * Two requirements make this an emitter of its own rather than a generator option:
 *
 *  - The emitted module has no imports, so importing a constant cannot drag the
 *    API client in behind it.
 *  - OpenAPI writes a path parameter as `/person/consents/{type}`. The emitter
 *    rewrites it to `/person/consents/:type`, the shape the hand-written
 *    `UPDATE_CONSENT_ROUTE` has, so a call site can move between the two sets
 *    unchanged.
 */

/** The subset of an OpenAPI document this emitter reads. */
export interface RouteSourceDocument {
  paths?: Record<string, Record<string, unknown> | undefined>
}

export interface RouteConstant {
  name: string
  path: string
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

/**
 * `/person/consents/{type}` becomes `/person/consents/:type`. Only the brace
 * form is rewritten; a segment that is already a colon parameter would mean the
 * document was written by hand rather than emitted, and is left alone so the
 * difference stays visible in review.
 */
export function toClientPathShape(openApiPath: string): string {
  return openApiPath.replace(/\{([^{}/]+)\}/g, ':$1')
}

/**
 * `getHealth` becomes `GET_HEALTH_ROUTE`. The operation id is the input rather
 * than the path plus method, because one path carries several operations
 * (`/person` is both `GET_PERSON_ROUTE` and `UPDATE_PERSON_ROUTE`) and only the
 * operation id distinguishes them. That makes an endpoint's `operationId` the
 * name of its constant: an endpoint that wants `ME_ROUTE` declares
 * `operationId: "me"`.
 */
export function toConstantName(operationId: string): string {
  const words = operationId
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
    .replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2')
    .split(/[^A-Za-z0-9]+/)
    .filter(Boolean)

  if (words.length === 0) {
    throw new Error(`operationId "${operationId}" yields no constant name`)
  }

  return `${words.join('_').toUpperCase()}_ROUTE`
}

/** Every operation in the document, as the constant it becomes. */
export function collectRouteConstants(document: RouteSourceDocument): RouteConstant[] {
  const constants = new Map<string, RouteConstant>()
  const operationIds = new Set<string>()

  for (const [openApiPath, pathItem] of Object.entries(document.paths ?? {})) {
    for (const [method, operation] of Object.entries(pathItem ?? {})) {
      if (!HTTP_METHODS.has(method.toLowerCase())) continue

      const operationId = (operation as { operationId?: unknown } | null)?.operationId
      if (typeof operationId !== 'string' || operationId.length === 0) {
        throw new Error(
          `${method.toUpperCase()} ${openApiPath} has no operationId. Every endpoint carries an explicit one — see apps/api/src/FinoboPlatform.Api/AGENTS.md.`,
        )
      }
      if (operationIds.has(operationId)) {
        throw new Error(`operationId "${operationId}" is used more than once`)
      }
      operationIds.add(operationId)

      const name = toConstantName(operationId)
      const existing = constants.get(name)
      if (existing) {
        throw new Error(
          `operationId "${operationId}" and another operation both emit ${name} (${existing.path})`,
        )
      }
      constants.set(name, { name, path: toClientPathShape(openApiPath) })
    }
  }

  // Sorted by name so the emitted bytes depend on the document's content and not
  // on its key order, which is what makes the generated-drift gate a real gate.
  return [...constants.values()].sort((a, b) => (a.name < b.name ? -1 : 1))
}

export function renderRouteModule(document: RouteSourceDocument, sourceLabel: string): string {
  const constants = collectRouteConstants(document)
  const lines = [
    '/**',
    ' * Generated from ' + sourceLabel + ' by scripts/emit-route-constants.ts.',
    ' * Do not edit manually — the next generation overwrites this file.',
    ' *',
    ' * No imports on purpose: importing a route must not pull in the API client.',
    ' */',
    '',
    ...constants.map((constant) => `export const ${constant.name} = '${constant.path}'`),
    '',
  ]
  return lines.join('\n')
}
