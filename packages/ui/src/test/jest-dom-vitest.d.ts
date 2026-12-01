import type { TestingLibraryMatchers } from '@testing-library/jest-dom/matchers'

// jest-dom 6.10 augments Vitest 4's one-parameter Assertion. Vitest 5's
// Assertion is <return type, received value>, so that merge does not apply.
declare module 'vitest' {
  // The body stays empty so the DOM matchers are merged onto Vitest's Assertion.
  // eslint-disable-next-line @typescript-eslint/no-empty-object-type
  interface Assertion<
    R extends void | Promise<void> = void,
    _Received = unknown,
  > extends TestingLibraryMatchers<unknown, R> {}
}
