import { expect, it, vi } from 'vitest'

// Safari before 16.4 throws a SyntaxError on a lookbehind, which most rules start with.
vi.stubGlobal(
  'RegExp',
  new Proxy(RegExp, {
    construct(target, [pattern, flags]: [string, string?]) {
      if (/\(\?<[=!]/.test(pattern)) {
        throw new SyntaxError('Invalid regular expression: invalid group specifier name')
      }
      return new target(pattern, flags)
    },
  }),
)

it('loads, and drops every payload, where the engine cannot compile a lookbehind', async () => {
  const { scrub, scrubErrorEvent } = await import('./scrub')

  expect(scrub('user@example.com')).toBeNull()
  expect(scrubErrorEvent({ message: 'user@example.com' })).toBeNull()
})
