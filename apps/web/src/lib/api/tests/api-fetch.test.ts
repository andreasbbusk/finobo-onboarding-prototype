import { ApiError, resetApiTransport } from '@finobo/api-contracts/client'
import { me } from '@finobo/api-contracts/generated/client'
import { getCookie, getRequestHeader } from '@tanstack/react-start/server'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ACCESS_TOKEN_COOKIE } from '~/lib/auth/cookie-names'
import { configureWebApiTransport } from '../configure-transport'

const getCookieMock = vi.mocked(getCookie)
const getRequestHeaderMock = vi.mocked(getRequestHeader)

describe('the generated API transport', () => {
  beforeEach(() => {
    configureWebApiTransport()
  })

  afterEach(() => {
    resetApiTransport()
    vi.unstubAllGlobals()
    getCookieMock.mockReset()
    getRequestHeaderMock.mockReset()
  })

  it('attaches a bearer token and parses JSON on 2xx', async () => {
    getCookieMock.mockImplementation((name: string) =>
      name === ACCESS_TOKEN_COOKIE ? 'access-token' : undefined,
    )
    const fetchMock = vi.fn().mockResolvedValue(
      new Response(JSON.stringify({ user: { id: 'user-1', email: null } }), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      }),
    )
    vi.stubGlobal('fetch', fetchMock)

    await expect(me()).resolves.toEqual({ user: { id: 'user-1', email: null } })
    expect(fetchMock).toHaveBeenCalledOnce()
    const call = fetchMock.mock.calls[0]
    expect(call).toBeDefined()
    const [url, init] = call as [string, RequestInit]
    expect(url).toBe('http://localhost:4001/auth/me')
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer access-token')
  })

  it('throws ApiError with the contract code on non-2xx JSON', async () => {
    getCookieMock.mockReturnValue(undefined)
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        new Response(JSON.stringify({ error: { code: 'unauthorized', message: 'nope' } }), {
          status: 401,
          headers: { 'content-type': 'application/json' },
        }),
      ),
    )

    await expect(me()).rejects.toSatisfy((error: unknown) => {
      return error instanceof ApiError && error.status === 401 && error.code === 'unauthorized'
    })
  })

  it('forwards the browser PostHog ids the server function call carried', async () => {
    const browserHeaders: Record<string, string> = {
      'x-finobo-posthog-distinct-id': 'ph-1',
      'x-finobo-posthog-session-id': 'session-1',
    }
    getRequestHeaderMock.mockImplementation(
      ((name: string) => browserHeaders[name]) as typeof getRequestHeader,
    )
    const fetchMock = vi.fn().mockResolvedValue(
      new Response(JSON.stringify({ user: { id: 'user-1', email: null } }), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      }),
    )
    vi.stubGlobal('fetch', fetchMock)

    await me()

    const [, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(init.headers).toMatchObject(browserHeaders)
  })
})
