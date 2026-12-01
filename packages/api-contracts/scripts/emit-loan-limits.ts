/**
 * JSON Schema has no keyword for a per-category count, so the API publishes its loan limits on every
 * request's `loans` as `x-max-loans-per-category`. This emits them as one constant the client can check.
 */

/** The subset of an OpenAPI document this emitter reads. */
export interface LoanLimitsSourceDocument {
  components?: {
    schemas?: Record<string, { properties?: Record<string, Record<string, unknown>> } | undefined>
  }
}

const EXTENSION = 'x-max-loans-per-category'

/** The one limits table the document publishes; several schemas carry it, so they have to agree. */
export function collectLoanLimits(document: LoanLimitsSourceDocument): Record<string, number> {
  const tables = new Set(
    Object.values(document.components?.schemas ?? {}).flatMap((schema) =>
      Object.values(schema?.properties ?? {}).flatMap((property) =>
        property[EXTENSION] === undefined ? [] : [JSON.stringify(property[EXTENSION])],
      ),
    ),
  )
  const [table] = tables
  if (table === undefined || tables.size > 1) {
    throw new Error(`Expected one ${EXTENSION} table in the document, found ${tables.size}.`)
  }
  return JSON.parse(table) as Record<string, number>
}

export function renderLoanLimitsModule(
  document: LoanLimitsSourceDocument,
  sourceLabel: string,
): string {
  const limits = collectLoanLimits(document)
  const lines = [
    '/**',
    ' * Generated from ' + sourceLabel + ' by scripts/emit-loan-limits.ts.',
    ' * Do not edit manually — the next generation overwrites this file.',
    ' */',
    '',
    `/** Most loans of each category a request may carry, as \`${EXTENSION}\` publishes them. */`,
    'export const MAX_LOANS_PER_CATEGORY = {',
    ...Object.entries(limits).map(([category, limit]) => `  ${category}: ${limit},`),
    '} as const',
    '',
  ]
  return lines.join('\n')
}
