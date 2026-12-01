import { ApiError } from '@finobo/api-contracts/client'
import { confirmPhoneChange, updatePhone } from '@finobo/api-contracts/generated/client'
import type { ApiErrorCode } from '@finobo/api-contracts/shared'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { confirmPhoneChange as confirm, startPhoneChange } from '../auth.phone'
import { AUTH_ERROR } from '../lib/auth-error-codes'

vi.mock('@finobo/api-contracts/generated/client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@finobo/api-contracts/generated/client')>()
  return { ...actual, updatePhone: vi.fn(), confirmPhoneChange: vi.fn() }
})

const updatePhoneMock = vi.mocked(updatePhone)
const confirmPhoneChangeMock = vi.mocked(confirmPhoneChange)

const flowId = '0b7e1c2a-4d5f-4e6a-8b9c-0d1e2f3a4b5c'

function refusal(status: number, code: ApiErrorCode) {
  return new ApiError(status, code, 'refused')
}

describe('startPhoneChange', () => {
  beforeEach(() => {
    updatePhoneMock.mockReset()
  })

  it('hands back the flow id the confirm step needs', async () => {
    updatePhoneMock.mockResolvedValue({ flowId })

    await expect(startPhoneChange({ phone: '+4520304050' })).resolves.toEqual({
      error: null,
      flowId,
    })
  })

  it.each([
    [400, 'bad_request', AUTH_ERROR.PHONE_UNCHANGED],
    [401, 'unauthorized', AUTH_ERROR.SESSION_EXPIRED],
    [429, 'too_many_requests', AUTH_ERROR.RATE_LIMITED],
    [502, 'bad_gateway', AUTH_ERROR.SERVICE_UNAVAILABLE],
    [404, 'not_found', AUTH_ERROR.UPDATE_PHONE_FAILED],
  ] as const)('maps a %i to %s', async (status, code, expected) => {
    updatePhoneMock.mockRejectedValue(refusal(status, code))

    await expect(startPhoneChange({ phone: '+4520304050' })).resolves.toEqual({ error: expected })
  })

  it('rethrows anything that is not an ApiError', async () => {
    updatePhoneMock.mockRejectedValue(new TypeError('fetch exploded'))

    await expect(startPhoneChange({ phone: '+4520304050' })).rejects.toThrow(TypeError)
  })
})

describe('confirmPhoneChange', () => {
  beforeEach(() => {
    confirmPhoneChangeMock.mockReset()
  })

  it('succeeds on the 204', async () => {
    confirmPhoneChangeMock.mockResolvedValue(undefined)

    await expect(confirm({ flowId, code: '123456' })).resolves.toEqual({ error: null })
    expect(confirmPhoneChangeMock).toHaveBeenCalledExactlyOnceWith({ flowId, code: '123456' })
  })

  it.each([
    [400, 'bad_request', AUTH_ERROR.INVALID_PHONE_CHANGE_CODE],
    [401, 'unauthorized', AUTH_ERROR.SESSION_EXPIRED],
    [429, 'too_many_requests', AUTH_ERROR.RATE_LIMITED],
  ] as const)('maps a %i to %s', async (status, code, expected) => {
    confirmPhoneChangeMock.mockRejectedValue(refusal(status, code))

    await expect(confirm({ flowId, code: '123456' })).resolves.toEqual({ error: expected })
  })
})
