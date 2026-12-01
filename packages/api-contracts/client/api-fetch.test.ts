import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import {
  ApiError,
  REQUEST_TIMEOUT_MS,
  apiFetch,
  configureApiTransport,
  resetApiTransport,
} from './api-fetch'
import { getHealth } from '../generated/contracts'

const originalFetch = globalThis.fetch

function respondWith(body: BodyInit | null, init: ResponseInit): void {
  globalThis.fetch = vi.fn(async () => new Response(body, init)) as typeof fetch
}

beforeEach(() => {
  configureApiTransport({ baseUrl: () => 'https://api.test' })
})

afterEach(() => {
  globalThis.fetch = originalFetch
  resetApiTransport()
  vi.restoreAllMocks()
})

describe('the error path the generator never writes', () => {
  it('carries the contract code off the envelope', async () => {
    respondWith(JSON.stringify({ error: { code: 'conflict', message: 'taken' } }), { status: 409 })
    const error = await apiFetch('/x').catch((thrown: unknown) => thrown)
    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({ status: 409, code: 'conflict', message: 'taken' })
  })

  it('keeps the details payload when the envelope carries one', async () => {
    respondWith(
      JSON.stringify({ error: { code: 'bad_request', message: 'nope', details: { field: 'a' } } }),
      { status: 400 },
    )
    const error = (await apiFetch('/x').catch((thrown: unknown) => thrown)) as ApiError
    expect(error.details).toEqual({ field: 'a' })
  })

  // The `'error'` fallback is the reason the mutator is hand-written: an
  // unparseable envelope must still let a caller branch on `code`.
  it('falls back to "error" when the body is not an envelope', async () => {
    respondWith('<html>502 from a proxy</html>', { status: 502, statusText: 'Bad Gateway' })
    const error = (await apiFetch('/x').catch((thrown: unknown) => thrown)) as ApiError
    expect(error.code).toBe('error')
    expect(error.message).toBe('Bad Gateway')
  })

  it('falls back to "error" on a code outside the contract enum', async () => {
    respondWith(JSON.stringify({ error: { code: 'teapot', message: 'nope' } }), { status: 418 })
    const error = (await apiFetch('/x').catch((thrown: unknown) => thrown)) as ApiError
    expect(error.code).toBe('error')
  })

  it('turns an aborted request into a 504 ApiError rather than a raw AbortError', async () => {
    globalThis.fetch = vi.fn(async () => {
      throw Object.assign(new Error('timed out'), { name: 'TimeoutError' })
    }) as unknown as typeof fetch
    const error = (await apiFetch('/x').catch((thrown: unknown) => thrown)) as ApiError
    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(504)
    expect(error.code).toBe('error')
  })

  it('rethrows a transport failure that is not a timeout', async () => {
    globalThis.fetch = vi.fn(async () => {
      throw new TypeError('network down')
    }) as unknown as typeof fetch
    await expect(apiFetch('/x')).rejects.toThrow(TypeError)
  })
})

describe('the success path', () => {
  it('returns the parsed body', async () => {
    respondWith(JSON.stringify({ status: 'ok' }), { status: 200 })
    await expect(apiFetch<{ status: string }>('/health')).resolves.toEqual({ status: 'ok' })
  })

  it('returns null for an empty body, which is what a 204 sends', async () => {
    respondWith(null, { status: 204 })
    await expect(apiFetch('/x')).resolves.toBeNull()
  })
})

describe('the transport seam', () => {
  it('refuses to run before the host installs one', async () => {
    resetApiTransport()
    await expect(apiFetch('/x')).rejects.toThrow(/No API transport configured/)
  })

  it('prefixes the generated path with the host base URL', async () => {
    respondWith(JSON.stringify({ status: 'ok' }), { status: 200 })
    await apiFetch('/health')
    expect(globalThis.fetch).toHaveBeenCalledWith('https://api.test/health', expect.anything())
  })

  it('lets the host supply per-request headers, and a per-call header wins', async () => {
    configureApiTransport({
      baseUrl: () => 'https://api.test',
      headers: () => ({ authorization: 'Bearer host', 'x-finobo-client-ip': '1.2.3.4' }),
    })
    respondWith(JSON.stringify({ status: 'ok' }), { status: 200 })
    await apiFetch('/health', { headers: { authorization: 'Bearer call' } })
    expect(globalThis.fetch).toHaveBeenCalledWith(
      'https://api.test/health',
      expect.objectContaining({
        headers: { authorization: 'Bearer call', 'x-finobo-client-ip': '1.2.3.4' },
      }),
    )
  })
})

describe('the timeout ceiling', () => {
  /**
   * A fetch that never settles on its own and rejects with whatever aborted it,
   * plus a promise that resolves once the mutator has actually called it — the
   * mutator awaits the host headers first, so the call is not synchronous.
   */
  function hangUntilAborted(): Promise<void> {
    let announce = (): void => {}
    const called = new Promise<void>((resolve) => {
      announce = resolve
    })
    globalThis.fetch = vi.fn((_input: unknown, init?: RequestInit) => {
      announce()
      return new Promise<Response>((_resolve, reject) => {
        const signal = init?.signal
        if (!signal) return
        signal.addEventListener('abort', () => {
          reject(signal.reason as Error)
        })
      })
    }) as unknown as typeof fetch
    return called
  }

  it("still lets a caller's own abort abort the request", async () => {
    const called = hangUntilAborted()
    const caller = new AbortController()
    const settled = apiFetch('/x', { signal: caller.signal }).catch((thrown: unknown) => thrown)

    await called
    caller.abort()

    const error = (await settled) as ApiError
    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(504)
  })

  // The regression this exists for: `init.signal ?? AbortSignal.timeout(...)`
  // never asks for a timeout once the caller supplies a signal, so a call site
  // passing one for cancellation silently loses the ceiling.
  it('still applies the ceiling when the caller supplies a signal', async () => {
    const ceiling = new AbortController()
    const timeout = vi.spyOn(AbortSignal, 'timeout').mockReturnValue(ceiling.signal)

    const called = hangUntilAborted()
    const caller = new AbortController()
    const settled = apiFetch('/x', { signal: caller.signal }).catch((thrown: unknown) => thrown)

    await called
    expect(timeout).toHaveBeenCalledWith(REQUEST_TIMEOUT_MS)

    ceiling.abort(Object.assign(new Error('timed out'), { name: 'TimeoutError' }))

    const error = (await settled) as ApiError
    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(504)
    expect(error.message).toContain(`${REQUEST_TIMEOUT_MS}ms`)
    // The ceiling firing must not reach back into the caller's own signal.
    expect(caller.signal.aborted).toBe(false)
  })

  it('asks for the ceiling when the caller supplies no signal at all', async () => {
    const timeout = vi.spyOn(AbortSignal, 'timeout')
    respondWith(JSON.stringify({ status: 'ok' }), { status: 200 })
    await apiFetch('/health')
    expect(timeout).toHaveBeenCalledWith(REQUEST_TIMEOUT_MS)
  })
})

describe('the generated client', () => {
  // The signature `apps/web` has to keep: `Promise<T>`, not
  // `Promise<{ data, status, headers }>`. Asserted at runtime here and, more
  // usefully, by `tsc` on this file — `payload` is typed `HealthResponse`.
  it('collapses onto today apiFetch<T> shape and routes through the mutator', async () => {
    respondWith(JSON.stringify({ status: 'ok' }), { status: 200 })
    const payload = await getHealth()
    expect(payload.status).toBe('ok')
    expect(globalThis.fetch).toHaveBeenCalledWith('https://api.test/health', expect.anything())
  })

  it('surfaces an API failure as the mutator ApiError', async () => {
    respondWith(JSON.stringify({ error: { code: 'internal_error', message: 'boom' } }), {
      status: 500,
    })
    await expect(getHealth()).rejects.toBeInstanceOf(ApiError)
  })
})
