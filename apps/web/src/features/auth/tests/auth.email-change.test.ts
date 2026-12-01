import { ApiError } from '@finobo/api-contracts/client'
import {
  confirmCurrentEmail as proveCurrent,
  confirmEmailChange as proveNew,
  updateEmail,
} from '@finobo/api-contracts/generated/client'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import {
  clearEmailChangeFlowId,
  getEmailChangeFlowId,
  setEmailChangeFlowId,
} from '~/lib/auth/session'

import { confirmCurrentEmail, confirmNewEmail, startEmailChange } from '../auth.email-change'
import { AUTH_ERROR } from '../lib/auth-error-codes'

vi.mock('@finobo/api-contracts/generated/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@finobo/api-contracts/generated/client')>()
  return {
    ...actual,
    updateEmail: vi.fn(),
    confirmCurrentEmail: vi.fn(),
    confirmEmailChange: vi.fn(),
  }
})

vi.mock('~/lib/auth/session', () => ({
  setEmailChangeFlowId: vi.fn(),
  getEmailChangeFlowId: vi.fn(),
  clearEmailChangeFlowId: vi.fn(),
}))

const startMock = vi.mocked(updateEmail)
const currentMock = vi.mocked(proveCurrent)
const newMock = vi.mocked(proveNew)
const setFlowIdMock = vi.mocked(setEmailChangeFlowId)
const getFlowIdMock = vi.mocked(getEmailChangeFlowId)
const clearFlowIdMock = vi.mocked(clearEmailChangeFlowId)

const flowId = '7d1b3c40-2a9e-4f18-8c73-5e2a6b9d4f01'
const typed = { code: '123456' }

beforeEach(() => {
  vi.resetAllMocks()
})

describe('startEmailChange', () => {
  it('holds the flow id in a cookie', async () => {
    startMock.mockResolvedValue({ flowId })

    await expect(startEmailChange({ email: 'ny@finobo.dk' })).resolves.toEqual({ error: null })
    expect(setFlowIdMock).toHaveBeenCalledExactlyOnceWith(flowId)
  })

  it('maps a refused address onto the unchanged-address key and sets no cookie', async () => {
    startMock.mockRejectedValue(new ApiError(400, 'bad_request', 'refused'))

    await expect(startEmailChange({ email: 'ny@finobo.dk' })).resolves.toEqual({
      error: AUTH_ERROR.EMAIL_UNCHANGED,
    })
    expect(setFlowIdMock).not.toHaveBeenCalled()
  })
})

describe('confirmCurrentEmail', () => {
  it('answers the expired key and reaches no API when no flow id is held', async () => {
    getFlowIdMock.mockReturnValue(undefined)

    await expect(confirmCurrentEmail(typed)).resolves.toEqual({
      error: AUTH_ERROR.EMAIL_CHANGE_EXPIRED,
    })
    expect(currentMock).not.toHaveBeenCalled()
  })

  // The second code is mailed now, so the cookie must outlive the first step's slow typing.
  it('sets the same flow id again and keeps it', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    currentMock.mockResolvedValue(undefined)

    await expect(confirmCurrentEmail(typed)).resolves.toEqual({ error: null })
    expect(currentMock).toHaveBeenCalledExactlyOnceWith({ ...typed, flowId })
    expect(setFlowIdMock).toHaveBeenCalledExactlyOnceWith(flowId)
    expect(clearFlowIdMock).not.toHaveBeenCalled()
  })

  it('maps a refused code onto the invalid-code key and keeps the cookie', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    currentMock.mockRejectedValue(new ApiError(400, 'bad_request', 'refused'))

    await expect(confirmCurrentEmail(typed)).resolves.toEqual({
      error: AUTH_ERROR.INVALID_EMAIL_CHANGE_CODE,
    })
    expect(setFlowIdMock).not.toHaveBeenCalled()
    expect(clearFlowIdMock).not.toHaveBeenCalled()
  })

  // The API moves the flow before it mails the second code, so a refused mail cannot be retried.
  it('asks to start over when the second mail was refused', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    currentMock.mockRejectedValue(new ApiError(502, 'bad_gateway', 'refused'))

    await expect(confirmCurrentEmail(typed)).resolves.toEqual({
      error: AUTH_ERROR.EMAIL_CHANGE_EXPIRED,
    })
  })
})

describe('confirmNewEmail', () => {
  it('answers the expired key and reaches no API when no flow id is held', async () => {
    getFlowIdMock.mockReturnValue(undefined)

    await expect(confirmNewEmail(typed)).resolves.toEqual({
      error: AUTH_ERROR.EMAIL_CHANGE_EXPIRED,
    })
    expect(newMock).not.toHaveBeenCalled()
  })

  it('clears the flow id once the change is applied', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    newMock.mockResolvedValue(undefined)

    await expect(confirmNewEmail(typed)).resolves.toEqual({ error: null })
    expect(clearFlowIdMock).toHaveBeenCalledOnce()
  })

  it('maps a conflict onto the email-in-use key', async () => {
    getFlowIdMock.mockReturnValue(flowId)
    newMock.mockRejectedValue(new ApiError(409, 'conflict', 'refused'))

    await expect(confirmNewEmail(typed)).resolves.toEqual({ error: AUTH_ERROR.EMAIL_IN_USE })
    expect(clearFlowIdMock).not.toHaveBeenCalled()
  })
})
