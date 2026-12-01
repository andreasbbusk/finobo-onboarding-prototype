import { ApiError } from '@finobo/api-contracts/client'
import {
  confirmPasswordReset as confirmReset,
  forgotPassword,
  type ConfirmPasswordResetResponse,
  type ForgotPasswordResponse,
} from '@finobo/api-contracts/generated/client'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import {
  clearPasswordResetFlowId,
  getPasswordResetFlowId,
  setPasswordResetFlowId,
  setSessionCookies,
} from '~/lib/auth/session'

import { confirmPasswordReset, startPasswordReset } from '../auth.reset'
import { AUTH_ERROR } from '../lib/auth-error-codes'

vi.mock('@finobo/api-contracts/generated/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@finobo/api-contracts/generated/client')>()
  return { ...actual, forgotPassword: vi.fn(), confirmPasswordReset: vi.fn() }
})

vi.mock('~/lib/auth/session', () => ({
  setSessionCookies: vi.fn(),
  setPasswordResetFlowId: vi.fn(),
  getPasswordResetFlowId: vi.fn(),
  clearPasswordResetFlowId: vi.fn(),
}))

const startMock = vi.mocked(forgotPassword)
const confirmMock = vi.mocked(confirmReset)
const setFlowIdMock = vi.mocked(setPasswordResetFlowId)
const getFlowIdMock = vi.mocked(getPasswordResetFlowId)
const clearFlowIdMock = vi.mocked(clearPasswordResetFlowId)
const setSessionCookiesMock = vi.mocked(setSessionCookies)

const flowId = '7d1b3c40-2a9e-4f18-8c73-5e2a6b9d4f01'

const opened: ForgotPasswordResponse = { flowId }

const reset: ConfirmPasswordResetResponse = {
  user: { id: 'user-1', email: 'kunde@finobo.dk' },
  session: {
    accessToken: 'issued-access-token',
    refreshToken: 'issued-refresh-token',
    expiresAt: 1_800_000_000,
  },
}

const typed = { code: '12345678', password: 'Nyt-Kodeord-1', confirm: 'Nyt-Kodeord-1' }

function refusal(status: number, code: 'bad_request' | 'bad_gateway', details?: unknown) {
  return new ApiError(status, code, 'refused', details)
}

beforeEach(() => {
  vi.resetAllMocks()
})

describe('startPasswordReset', () => {
  // The confirm step needs the flow id, and it must never reach JavaScript.
  it('holds the flow id in a cookie and returns nothing about it', async () => {
    startMock.mockResolvedValue(opened)

    await expect(startPasswordReset({ email: 'kunde@finobo.dk' })).resolves.toEqual({
      error: null,
    })
    expect(setFlowIdMock).toHaveBeenCalledExactlyOnceWith(flowId)
  })

  // No branch for an unknown address, so the form cannot disclose one.
  it('treats every accepted answer the same, whatever the address was', async () => {
    startMock.mockResolvedValue(opened)

    const answered = await startPasswordReset({ email: 'ingen@finobo.dk' })

    expect(answered).toEqual({ error: null })
    expect(setSessionCookiesMock).not.toHaveBeenCalled()
  })

  it('maps an outage onto the service-unavailable key', async () => {
    startMock.mockRejectedValue(refusal(502, 'bad_gateway'))

    await expect(startPasswordReset({ email: 'kunde@finobo.dk' })).resolves.toEqual({
      error: AUTH_ERROR.SERVICE_UNAVAILABLE,
    })
    expect(setFlowIdMock).not.toHaveBeenCalled()
  })
})

describe('confirmPasswordReset', () => {
  it('presents the flow id the cookie holds alongside the code and the password', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    confirmMock.mockResolvedValue(reset)

    await confirmPasswordReset(typed)

    expect(confirmMock).toHaveBeenCalledExactlyOnceWith({ ...typed, flowId })
  })

  it('sets the session the reset issued and clears the flow id', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    confirmMock.mockResolvedValue(reset)

    await expect(confirmPasswordReset(typed)).resolves.toEqual({
      error: null,
      user: reset.user,
    })
    expect(setSessionCookiesMock).toHaveBeenCalledExactlyOnceWith(reset.session)
    expect(clearFlowIdMock).toHaveBeenCalledOnce()
  })

  it('answers the expired key and reaches no API when no flow id is held', async () => {
    getFlowIdMock.mockReturnValue(undefined)

    await expect(confirmPasswordReset(typed)).resolves.toEqual({
      error: AUTH_ERROR.RESET_EXPIRED,
    })
    expect(confirmMock).not.toHaveBeenCalled()
  })

  it('maps the one refusal onto the invalid-code key and keeps the flow id', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    confirmMock.mockRejectedValue(refusal(400, 'bad_request'))

    await expect(confirmPasswordReset(typed)).resolves.toEqual({
      error: AUTH_ERROR.INVALID_RESET_CODE,
    })
    expect(clearFlowIdMock).not.toHaveBeenCalled()
    expect(setSessionCookiesMock).not.toHaveBeenCalled()
  })

  // The two 401s mean opposite things about the password, so each needs its own key.
  it.each([
    [false, AUTH_ERROR.RESET_PASSWORD_REFUSED],
    [true, AUTH_ERROR.PASSWORD_UPDATED_SIGN_IN_AGAIN],
  ])('reads passwordChanged %s off the 401 details', async (passwordChanged, expected) => {
    getFlowIdMock.mockReturnValue(flowId)
    confirmMock.mockRejectedValue(new ApiError(401, 'unauthorized', 'refused', { passwordChanged }))

    await expect(confirmPasswordReset(typed)).resolves.toEqual({ error: expected })
    expect(clearFlowIdMock).toHaveBeenCalledOnce()
    expect(setSessionCookiesMock).not.toHaveBeenCalled()
  })

  it('falls back to the session key where the 401 details will not parse', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    confirmMock.mockRejectedValue(new ApiError(401, 'unauthorized', 'refused'))

    await expect(confirmPasswordReset(typed)).resolves.toEqual({
      error: AUTH_ERROR.SESSION_EXPIRED,
    })
  })
})
