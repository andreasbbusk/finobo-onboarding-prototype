import { expect, it, vi } from 'vitest'

import { scrub, scrubErrorEvent } from './scrub'

vi.mock('../../../apps/api/pii-redaction.json', () => ({ default: { keys: {} } }))

it('drops every payload while the rules file does not load', () => {
  expect(scrub('user@example.com')).toBeNull()
  expect(scrubErrorEvent({ message: 'user@example.com' })).toBeNull()
})
