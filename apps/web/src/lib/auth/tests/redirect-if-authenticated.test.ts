import { ApiError } from '@finobo/api-contracts/client'
import { me } from '@finobo/api-contracts/generated/client'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getRedirectTo } from '~/test/redirect'

import { redirectIfAuthenticated, redirectUnlessSignedOut } from '../redirect-if-authenticated'
import { getAccessToken } from '../session'

vi.mock('@finobo/api-contracts/generated/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@finobo/api-contracts/generated/client')>()
  return { ...actual, me: vi.fn() }
})

vi.mock('../session', () => ({
  getAccessToken: vi.fn(),
}))

const meMock = vi.mocked(me)
const getAccessTokenMock = vi.mocked(getAccessToken)

describe('redirectIfAuthenticated', () => {
  beforeEach(() => {
    meMock.mockReset()
    getAccessTokenMock.mockReset()
  })

  it('lets the page render when there is no session cookie', async () => {
    getAccessTokenMock.mockReturnValue(undefined)
    await expect(redirectIfAuthenticated()).resolves.toBeUndefined()
    expect(meMock).not.toHaveBeenCalled()
  })

  it('sends a signed-in user to the dashboard', async () => {
    getAccessTokenMock.mockReturnValue('access-token')
    meMock.mockResolvedValue({ user: { id: 'user-1', email: null } })

    await expect(redirectIfAuthenticated()).rejects.toSatisfy(
      (error: unknown) => getRedirectTo(error) === '/dashboard',
    )
  })

  it.each([401, 403])('lets the page render when /auth/me answers %s', async (status) => {
    getAccessTokenMock.mockReturnValue('access-token')
    meMock.mockRejectedValue(new ApiError(status, 'error', 'refused'))

    await expect(redirectIfAuthenticated()).resolves.toBeUndefined()
  })

  it('rethrows a failure that is not an API answer', async () => {
    getAccessTokenMock.mockReturnValue('access-token')
    const failure = new Error('network down')
    meMock.mockRejectedValue(failure)

    await expect(redirectIfAuthenticated()).rejects.toBe(failure)
  })
})

describe('redirectUnlessSignedOut', () => {
  beforeEach(() => {
    meMock.mockReset()
    getAccessTokenMock.mockReset()
  })

  it('lets the visitor through when there is no session cookie', async () => {
    getAccessTokenMock.mockReturnValue(undefined)
    await expect(redirectUnlessSignedOut()).resolves.toBeUndefined()
    expect(meMock).not.toHaveBeenCalled()
  })

  it('lets the visitor through when /auth/me answers 401', async () => {
    getAccessTokenMock.mockReturnValue('access-token')
    meMock.mockRejectedValue(new ApiError(401, 'error', 'refused'))

    await expect(redirectUnlessSignedOut()).resolves.toBeUndefined()
  })

  it('sends a signed-in user to the dashboard', async () => {
    getAccessTokenMock.mockReturnValue('access-token')
    meMock.mockResolvedValue({ user: { id: 'user-1', email: null } })

    await expect(redirectUnlessSignedOut()).rejects.toSatisfy(
      (error: unknown) => getRedirectTo(error) === '/dashboard',
    )
  })

  it.each([
    ['429', new ApiError(429, 'error', 'slow down')],
    ['502', new ApiError(502, 'error', 'bad gateway')],
    ['500', new ApiError(500, 'error', 'broken')],
    ['a network failure', new Error('network down')],
  ])('leaves %s to the dashboard guard', async (_, failure) => {
    getAccessTokenMock.mockReturnValue('access-token')
    meMock.mockRejectedValue(failure)

    await expect(redirectUnlessSignedOut()).rejects.toSatisfy(
      (error: unknown) => getRedirectTo(error) === '/dashboard',
    )
  })
})
