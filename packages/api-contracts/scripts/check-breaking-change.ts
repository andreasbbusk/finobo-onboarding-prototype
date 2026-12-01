/**
 * CLI half of the breaking-change gate.
 *
 *   tsx scripts/check-breaking-change.ts <before.json> <after.json>
 *
 * Findings are always printed. Exit code 1 unless `CONTRACT_BREAK_WAIVED` is
 * `true`, which is how the waiver label on a pull request lifts the gate without
 * hiding what it found. Unset, nothing can waive it and no label is offered.
 */
import { readFileSync } from 'node:fs'

import {
  findBreakingChanges,
  formatFindings,
  type OpenApiDocumentLike,
} from './openapi-breaking-change'

const [before, after] = process.argv.slice(2)
if (!before || !after) {
  process.stderr.write('usage: check-breaking-change.ts <before.json> <after.json>\n')
  process.exit(2)
}

const read = (path: string) => JSON.parse(readFileSync(path, 'utf8')) as OpenApiDocumentLike
const findings = findBreakingChanges(read(before), read(after))

process.stdout.write(`${formatFindings(findings)}\n`)

if (findings.length === 0) process.exit(0)

if (process.env.CONTRACT_BREAK_WAIVED === 'true') {
  process.stdout.write('Waived by label — the findings above stand for the reviewer.\n')
  process.exit(0)
}

// Only the gate the label waives sets the variable; contracts-behind.sh leaves it unset.
if (process.env.CONTRACT_BREAK_WAIVED === 'false') {
  process.stdout.write(
    'Add the "contract-breaking-change" label to the pull request to waive this gate.\n',
  )
}
process.exit(1)
