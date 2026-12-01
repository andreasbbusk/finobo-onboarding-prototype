import { ApiError } from '@finobo/api-contracts/client'
import { me, type MeResponse } from '@finobo/api-contracts/generated/client'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getRedirectTo } from '~/test/redirect'

import { getAccessToken } from '../session'
import { verifySession } from '../verify-session'
import { runWithVerifySessionCache } from '../verify-session-cache'

vi.mock('@finobo/api-contracts/generated/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@finobo/api-contracts/generated/client')>()
  return { ...actual, me: vi.fn() }
})

vi.mock('../session', () => ({
  getAccessToken: vi.fn(),
}))

const meMock = vi.mocked(me)
const getAccessTokenMock = vi.mocked(getAccessToken)

const meResponse: MeResponse = { user: { id: 'user-1', email: null } }

describe('verifySession', () => {
  beforeEach(() => {
    meMock.mockReset()
    getAccessTokenMock.mockReset()
  })

  it('redirects to login when there is no access token', async () => {
    getAccessTokenMock.mockReturnValue(undefined)

    await expect(verifySession()).rejects.toSatisfy(
      (error: unknown) => getRedirectTo(error) === '/login',
    )
    expect(meMock).not.toHaveBeenCalled()
  })

  it('returns /auth/me when the session is valid', async () => {
    getAccessTokenMock.mockReturnValue('access-token')
    meMock.mockResolvedValue(meResponse)

    await expect(runWithVerifySessionCache(() => verifySession())).resolves.toEqual(meResponse)
    expect(meMock).toHaveBeenCalledOnce()
  })

  it('redirects to login on 401 from /auth/me', async () => {
    getAccessTokenMock.mockReturnValue('stale-token')
    meMock.mockRejectedValue(new ApiError(401, 'unauthorized', 'expired'))

    await expect(verifySession()).rejects.toSatisfy(
      (error: unknown) => getRedirectTo(error) === '/login',
    )
  })

  it('rethrows a 403 from /auth/me instead of redirecting', async () => {
    getAccessTokenMock.mockReturnValue('access-token')
    const forbidden = new ApiError(403, 'forbidden', 'forbidden')
    meMock.mockRejectedValue(forbidden)

    await expect(verifySession()).rejects.toBe(forbidden)
  })

  it.each([429, 502])('redirects recoverable upstream status %s to login', async (status) => {
    getAccessTokenMock.mockReturnValue('access-token')
    meMock.mockRejectedValue(new ApiError(status, 'error', 'temporarily unavailable'))

    await expect(verifySession()).rejects.toSatisfy(
      (error: unknown) => getRedirectTo(error) === '/login',
    )
  })
})
