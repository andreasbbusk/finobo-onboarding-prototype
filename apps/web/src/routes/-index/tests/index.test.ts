import { beforeEach, describe, expect, it, vi } from 'vitest'

import { redirectRootVisitor } from '~/lib/auth/session-guards.functions'
import { getRedirectTo } from '~/test/redirect'

import { Route } from '../../index'

vi.mock('~/lib/auth/session-guards.functions', () => ({
  redirectRootVisitor: vi.fn(),
}))

const redirectRootVisitorMock = vi.mocked(redirectRootVisitor)

async function visitRoot(search: Record<string, string>): Promise<unknown> {
  const beforeLoad = Route.options.beforeLoad as unknown as (context: {
    search: object
  }) => Promise<void>
  return beforeLoad({ search }).catch((error: unknown) => error)
}

describe('/', () => {
  beforeEach(() => {
    redirectRootVisitorMock.mockReset()
  })

  it('sends a signed-out visitor to onboarding with the campaign tags', async () => {
    redirectRootVisitorMock.mockResolvedValue(undefined)

    const thrown = await visitRoot({ utm_source: 'x', gclid: 'y' })

    expect(getRedirectTo(thrown)).toBe('/onboarding')
    expect(thrown).toMatchObject({ options: { search: { utm_source: 'x', gclid: 'y' } } })
  })

  it('leaves a signed-in visitor to the guard redirect', async () => {
    const toDashboard = new Error('redirect to /dashboard')
    redirectRootVisitorMock.mockRejectedValue(toDashboard)

    await expect(visitRoot({})).resolves.toBe(toDashboard)
  })
})
