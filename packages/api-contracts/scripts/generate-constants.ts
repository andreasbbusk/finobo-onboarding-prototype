/**
 * Writes the emitted constants. Kept separate from the emitters so each stays
 * a pure module a test can import without it writing files.
 */
import { readFileSync, writeFileSync } from 'node:fs'
import { dirname, join, relative } from 'node:path'
import { fileURLToPath } from 'node:url'

import { renderLoanLimitsModule, type LoanLimitsSourceDocument } from './emit-loan-limits'
import { renderRouteModule, type RouteSourceDocument } from './emit-route-constants'

const packageRoot = join(dirname(fileURLToPath(import.meta.url)), '..')
const applicationDocument = join(packageRoot, '..', '..', 'apps', 'api', 'openapi.json')

const targets = [
  {
    document: applicationDocument,
    output: join(packageRoot, 'generated', 'routes.ts'),
    render: renderRouteModule,
  },
  {
    document: join(packageRoot, '__fixtures__', 'contract-shapes.openapi.json'),
    output: join(packageRoot, '__fixtures__', 'generated', 'routes.ts'),
    render: renderRouteModule,
  },
  {
    document: applicationDocument,
    output: join(packageRoot, 'generated', 'loan-limits.ts'),
    render: renderLoanLimitsModule,
  },
]

for (const target of targets) {
  const document = JSON.parse(readFileSync(target.document, 'utf8')) as RouteSourceDocument &
    LoanLimitsSourceDocument
  const label = relative(packageRoot, target.document).replaceAll('\\', '/')
  writeFileSync(target.output, target.render(document, label), 'utf8')
  process.stdout.write(`emitted ${relative(packageRoot, target.output)} from ${label}\n`)
}
