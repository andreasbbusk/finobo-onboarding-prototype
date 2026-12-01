import rulesFile from '../../../apps/api/pii-redaction.json' with { type: 'json' }

import { FILTERED, parseRules, type RedactionContext } from './rules'

const MAX_DEPTH = 20

// An error event's breadcrumbs are the trail before the failure, not the failure, so every rule applies there.
const BREADCRUMBS_KEY = 'breadcrumbs'

let loaded: ReturnType<typeof parseRules> | undefined

// Parsed on first use, which only the walk inside scrubIn's try reaches, so rules that fail to load drop the payload.
function rules() {
  return (loaded ??= parseRules(rulesFile))
}

/** The payload's JSON form with every rule applied, for anything but an error event, or null where redaction fails. */
export function scrub(payload: unknown): unknown {
  return scrubIn(payload, 'outsideErrorEvent')
}

/** An error event's JSON form: its own fields keep personal data, its breadcrumbs lose everything `scrub` filters. */
export function scrubErrorEvent(payload: unknown): unknown {
  return scrubIn(payload, 'errorEvent')
}

function scrubIn(payload: unknown, context: RedactionContext): unknown {
  try {
    // A cycle or a bigint throws here, so the payload is dropped instead of shipped.
    return scrubNode(JSON.parse(JSON.stringify(payload)), 0, context)
  } catch {
    // Fail closed: dropping the payload beats sending it unredacted.
    return null
  }
}

function scrubNode(node: unknown, depth: number, context: RedactionContext): unknown {
  if (typeof node === 'string') {
    return rules().scrubString(node, context)
  }
  if (node === null || typeof node !== 'object') {
    return node
  }
  if (depth >= MAX_DEPTH) {
    return FILTERED
  }
  if (Array.isArray(node)) {
    return node.map((entry) => scrubNode(entry, depth + 1, context))
  }
  // fromEntries defines each key, so a `__proto__` key stays data instead of setting the prototype.
  return Object.fromEntries(
    Object.entries(node).map(([key, entry]) => [
      key,
      scrubEntry(
        key,
        entry,
        depth,
        depth === 0 && key === BREADCRUMBS_KEY ? 'outsideErrorEvent' : context,
      ),
    ]),
  )
}

function scrubEntry(
  key: string,
  entry: unknown,
  depth: number,
  context: RedactionContext,
): unknown {
  if (rules().isSensitiveKey(key, context)) {
    return FILTERED
  }
  if (rules().isQueryKey(key)) {
    // A query string in any other shape is filtered whole; only its string form keeps the names.
    return entry === null
      ? null
      : typeof entry === 'string'
        ? rules().scrubQuery(entry, context)
        : FILTERED
  }
  return scrubNode(entry, depth + 1, context)
}
