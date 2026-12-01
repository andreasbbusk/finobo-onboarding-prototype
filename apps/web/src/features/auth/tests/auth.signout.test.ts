import * as generatedClient from '@finobo/api-contracts/generated/client'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { clearSessionCookies } from '~/lib/auth/session'

import { signOutDevice } from '../auth.signout'

vi.mock('@finobo/api-contracts/generated/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@finobo/api-contracts/generated/client')>()
  return Object.fromEntries(
    Object.entries(actual).map(([name, value]) => [
      name,
      typeof value === 'function' ? vi.fn() : value,
    ]),
  )
})

vi.mock('~/lib/auth/session', () => ({
  clearSessionCookies: vi.fn(),
}))

const clearSessionCookiesMock = vi.mocked(clearSessionCookies)
const fetchMock = vi.fn()

/** The generated client's functions, each replaced by a mock above. */
const clientFunctions: unknown[] = Object.values(generatedClient).filter((value) =>
  vi.isMockFunction(value),
)

describe('signOutDevice', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.stubGlobal('fetch', fetchMock)
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it("clears this device's session cookies", async () => {
    await signOutDevice()

    expect(clearSessionCookiesMock).toHaveBeenCalledOnce()
  })

  // The only revoke the API offers signs out every device, so none belongs here (D178).
  it('reaches no API endpoint', async () => {
    await signOutDevice()

    expect(clientFunctions).not.toHaveLength(0)
    for (const clientFunction of clientFunctions) {
      expect(clientFunction).not.toHaveBeenCalled()
    }
    expect(fetchMock).not.toHaveBeenCalled()
  })
})
