import { ApiError } from '@finobo/api-contracts/client'
import {
  confirmSignUp,
  signup,
  verifyEmail,
  type ConfirmSignUpResponse,
  type SignUpResponse,
} from '@finobo/api-contracts/generated/client'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import {
  clearSignupFlowId,
  getSignupFlowId,
  setSessionCookies,
  setSignupFlowId,
} from '~/lib/auth/session'

import { confirmRegistration, resendRegistration, startRegistration } from '../auth.registration'
import { AUTH_ERROR } from '../lib/auth-error-codes'

vi.mock('@finobo/api-contracts/generated/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@finobo/api-contracts/generated/client')>()
  return { ...actual, signup: vi.fn(), confirmSignUp: vi.fn(), verifyEmail: vi.fn() }
})

vi.mock('~/lib/auth/session', () => ({
  setSessionCookies: vi.fn(),
  setSignupFlowId: vi.fn(),
  getSignupFlowId: vi.fn(),
  clearSignupFlowId: vi.fn(),
}))

const signupMock = vi.mocked(signup)
const confirmMock = vi.mocked(confirmSignUp)
const resendMock = vi.mocked(verifyEmail)
const setFlowIdMock = vi.mocked(setSignupFlowId)
const getFlowIdMock = vi.mocked(getSignupFlowId)
const clearFlowIdMock = vi.mocked(clearSignupFlowId)
const setSessionCookiesMock = vi.mocked(setSessionCookies)

const flowId = '4c9f2e10-8b7a-4d31-9f42-1c6b5e8a7d20'

const opened: SignUpResponse = { flowId }

const confirmed: ConfirmSignUpResponse = {
  user: { id: 'user-1', email: 'ny.kunde@finobo.dk' },
  session: {
    accessToken: 'issued-access-token',
    refreshToken: 'issued-refresh-token',
    expiresAt: 1_800_000_000,
  },
}

const typed = { email: 'ny.kunde@finobo.dk', first_name: 'Ada', last_name: 'Lovelace' }

function refusal(status: number, code: 'bad_request' | 'conflict' | 'bad_gateway') {
  return new ApiError(status, code, 'refused')
}

beforeEach(() => {
  vi.resetAllMocks()
})

describe('startRegistration', () => {
  // The confirm step needs the flow id, and it must never reach JavaScript.
  it('holds the flow id in a cookie and returns nothing about it', async () => {
    signupMock.mockResolvedValue(opened)

    await expect(startRegistration(typed)).resolves.toEqual({ error: null })
    expect(setFlowIdMock).toHaveBeenCalledExactlyOnceWith(flowId)
  })

  it('sets no session, because no account exists yet', async () => {
    signupMock.mockResolvedValue(opened)

    await startRegistration(typed)

    expect(setSessionCookiesMock).not.toHaveBeenCalled()
  })

  // Sign-up discloses existence by design.
  it('maps the conflict onto the account-exists key', async () => {
    signupMock.mockRejectedValue(refusal(409, 'conflict'))

    await expect(startRegistration(typed)).resolves.toEqual({
      error: AUTH_ERROR.ACCOUNT_EXISTS,
    })
    expect(setFlowIdMock).not.toHaveBeenCalled()
  })

  it('maps an outage onto the service-unavailable key', async () => {
    signupMock.mockRejectedValue(refusal(502, 'bad_gateway'))

    await expect(startRegistration(typed)).resolves.toEqual({
      error: AUTH_ERROR.SERVICE_UNAVAILABLE,
    })
  })
})

describe('confirmRegistration', () => {
  it('presents the flow id the cookie holds alongside the code', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    confirmMock.mockResolvedValue(confirmed)

    await confirmRegistration({ code: '12345678' })

    expect(confirmMock).toHaveBeenCalledExactlyOnceWith({ flowId, code: '12345678' })
  })

  it('sets the session the confirmation issued and clears the flow id', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    confirmMock.mockResolvedValue(confirmed)

    await expect(confirmRegistration({ code: '12345678' })).resolves.toEqual({
      error: null,
      user: confirmed.user,
    })
    expect(setSessionCookiesMock).toHaveBeenCalledExactlyOnceWith(confirmed.session)
    expect(clearFlowIdMock).toHaveBeenCalledOnce()
  })

  it('answers the expired key and reaches no API when no flow id is held', async () => {
    getFlowIdMock.mockReturnValue(undefined)

    await expect(confirmRegistration({ code: '12345678' })).resolves.toEqual({
      error: AUTH_ERROR.SIGNUP_EXPIRED,
    })
    expect(confirmMock).not.toHaveBeenCalled()
  })

  it('maps the one refusal onto the invalid-code key and keeps the flow id', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    confirmMock.mockRejectedValue(refusal(400, 'bad_request'))

    await expect(confirmRegistration({ code: '12345678' })).resolves.toEqual({
      error: AUTH_ERROR.INVALID_SIGNUP_CODE,
    })
    expect(clearFlowIdMock).not.toHaveBeenCalled()
    expect(setSessionCookiesMock).not.toHaveBeenCalled()
  })
})

describe('resendRegistration', () => {
  it('asks for the pending code again with the flow id the cookie holds', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    resendMock.mockResolvedValue(undefined)

    await expect(resendRegistration()).resolves.toEqual({ error: null })
    expect(resendMock).toHaveBeenCalledExactlyOnceWith({ flowId })
  })

  it('answers the expired key and reaches no API when no flow id is held', async () => {
    getFlowIdMock.mockReturnValue(undefined)

    await expect(resendRegistration()).resolves.toEqual({ error: AUTH_ERROR.SIGNUP_EXPIRED })
    expect(resendMock).not.toHaveBeenCalled()
  })

  it('maps the one refusal onto the expired key, since nothing is left to confirm', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    resendMock.mockRejectedValue(refusal(400, 'bad_request'))

    await expect(resendRegistration()).resolves.toEqual({ error: AUTH_ERROR.SIGNUP_EXPIRED })
  })

  it('clears the held flow id when the flow is gone', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    resendMock.mockRejectedValue(refusal(400, 'bad_request'))

    await resendRegistration()

    expect(clearFlowIdMock).toHaveBeenCalledOnce()
  })

  it('keeps the held flow id when the refusal is not an expired flow', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    resendMock.mockRejectedValue(refusal(502, 'bad_gateway'))

    await expect(resendRegistration()).resolves.toEqual({
      error: AUTH_ERROR.SERVICE_UNAVAILABLE,
    })
    expect(clearFlowIdMock).not.toHaveBeenCalled()
  })
})
