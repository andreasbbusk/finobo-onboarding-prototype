import { CLIENT_IP_HEADER } from '@finobo/api-contracts/shared'
import { resetApiTransport } from '@finobo/api-contracts/client'
import { me } from '@finobo/api-contracts/generated/client'
import { getRequestHeader } from '@tanstack/react-start/server'
import { afterEach, expect, it, vi } from 'vitest'

import { configureWebApiTransport } from '../configure-transport'

afterEach(() => {
  resetApiTransport()
  vi.unstubAllGlobals()
  vi.unstubAllEnvs()
  vi.mocked(getRequestHeader).mockReset()
})

it('forwards the last X-Forwarded-For entry, which the ingress appended, and ignores x-real-ip', async () => {
  const headers: Record<string, string> = {
    'x-real-ip': '203.0.113.9',
    'x-forwarded-for': '203.0.113.9, 198.51.100.7',
  }
  vi.mocked(getRequestHeader).mockImplementation((name: string) => headers[name])
  vi.stubEnv('TRUSTED_PROXY_SECRET', 'secret')
  const fetchMock = vi.fn().mockResolvedValue(
    new Response(JSON.stringify({ user: { id: 'user-1', email: null } }), {
      status: 200,
      headers: { 'content-type': 'application/json' },
    }),
  )
  vi.stubGlobal('fetch', fetchMock)
  configureWebApiTransport()

  await me()

  const [, init] = fetchMock.mock.calls[0] as [string, RequestInit]
  expect((init.headers as Record<string, string>)[CLIENT_IP_HEADER]).toBe('198.51.100.7')
})
