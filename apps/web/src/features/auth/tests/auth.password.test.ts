import { ApiError } from '@finobo/api-contracts/client'
import {
  updatePassword,
  type AuthSession,
  type UpdatePasswordResponse,
} from '@finobo/api-contracts/generated/client'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { clearSessionCookies, setSessionCookies } from '~/lib/auth/session'

import { changePassword } from '../auth.password'
import { AUTH_ERROR } from '../lib/auth-error-codes'

vi.mock('@finobo/api-contracts/generated/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@finobo/api-contracts/generated/client')>()
  return { ...actual, updatePassword: vi.fn() }
})

vi.mock('~/lib/auth/session', () => ({
  setSessionCookies: vi.fn(),
  clearSessionCookies: vi.fn(),
}))

const updatePasswordMock = vi.mocked(updatePassword)
const setSessionCookiesMock = vi.mocked(setSessionCookies)
const clearSessionCookiesMock = vi.mocked(clearSessionCookies)

const replacement: AuthSession = {
  accessToken: 'fresh-access-token',
  refreshToken: 'fresh-refresh-token',
  expiresAt: 1_800_000_000,
}

const changed: UpdatePasswordResponse = {
  user: { id: 'user-1', email: 'kunde@finobo.dk' },
  session: replacement,
}

const typed = { password: 'Sommerfugl1-', confirm: 'Sommerfugl1-' }

function refusal(status: number, code: 'unauthorized' | 'internal_error', details?: unknown) {
  return new ApiError(status, code, 'refused', details)
}

describe('changePassword', () => {
  beforeEach(() => {
    updatePasswordMock.mockReset()
    setSessionCookiesMock.mockReset()
    clearSessionCookiesMock.mockReset()
  })

  it('replaces the session cookies with the pair the change returned', async () => {
    updatePasswordMock.mockResolvedValue(changed)

    await expect(changePassword(typed)).resolves.toEqual({ error: null, user: changed.user })
    expect(setSessionCookiesMock).toHaveBeenCalledExactlyOnceWith(replacement)
    expect(clearSessionCookiesMock).not.toHaveBeenCalled()
  })

  it('tells the customer to use the current password when the directory refused the new one', async () => {
    updatePasswordMock.mockRejectedValue(refusal(401, 'unauthorized', { passwordChanged: false }))

    await expect(changePassword(typed)).resolves.toEqual({
      error: AUTH_ERROR.PASSWORD_UNCHANGED_SIGN_IN_AGAIN,
    })
  })

  it('tells the customer to use the new password when only the re-sign-in failed', async () => {
    updatePasswordMock.mockRejectedValue(refusal(401, 'unauthorized', { passwordChanged: true }))

    await expect(changePassword(typed)).resolves.toEqual({
      error: AUTH_ERROR.PASSWORD_UPDATED_SIGN_IN_AGAIN,
    })
  })

  it.each([true, false])(
    'clears the session cookies on a 401 (passwordChanged %s)',
    async (passwordChanged) => {
      updatePasswordMock.mockRejectedValue(refusal(401, 'unauthorized', { passwordChanged }))

      await changePassword(typed)

      expect(clearSessionCookiesMock).toHaveBeenCalledOnce()
      expect(setSessionCookiesMock).not.toHaveBeenCalled()
    },
  )

  it('claims nothing about the password when the 401 carries no readable details', async () => {
    updatePasswordMock.mockRejectedValue(refusal(401, 'unauthorized', { changed: 'maybe' }))

    await expect(changePassword(typed)).resolves.toEqual({ error: AUTH_ERROR.SESSION_EXPIRED })
    expect(clearSessionCookiesMock).toHaveBeenCalledOnce()
  })

  // Makes the cleared-cookie tests above evidence.
  it('leaves the cookies alone on a failure that is not a 401', async () => {
    updatePasswordMock.mockRejectedValue(refusal(500, 'internal_error'))

    await expect(changePassword(typed)).resolves.toEqual({
      error: AUTH_ERROR.UPDATE_PASSWORD_FAILED,
    })
    expect(clearSessionCookiesMock).not.toHaveBeenCalled()
    expect(setSessionCookiesMock).not.toHaveBeenCalled()
  })

  it('rethrows anything that is not an ApiError', async () => {
    updatePasswordMock.mockRejectedValue(new TypeError('fetch exploded'))

    await expect(changePassword(typed)).rejects.toThrow(TypeError)
  })
})
