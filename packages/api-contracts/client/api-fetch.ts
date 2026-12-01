/**
 * The transport the generated client is built on.
 *
 * Hand-written on purpose. Orval writes the request line and nothing else, so
 * the error path — `ApiError`, its typed `code`, and the `'error'` fallback for
 * a response with no parseable envelope — is never generator output and cannot
 * be silently rewritten by a regeneration.
 */
import { apiErrorCodeSchema, type ApiErrorCode } from '../shared/errors'

/**
 * Error thrown when the API responds with a non-2xx status. `code` is the typed
 * contract enum; `'error'` marks a response with no parseable envelope (HTML
 * from a proxy, unknown code) so callers can still branch safely.
 */
export class ApiError extends Error {
  readonly status: number
  readonly code: ApiErrorCode | 'error'
  readonly details?: unknown

  constructor(status: number, code: ApiErrorCode | 'error', message: string, details?: unknown) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.details = details
  }
}

/**
 * Ceiling for a single API call, so an unreachable API surfaces as a handled
 * `ApiError` the caller can render rather than a request that hangs until
 * something upstream drops it.
 */
export const REQUEST_TIMEOUT_MS = 20_000

/**
 * `AbortSignal.timeout()` rejects with a `TimeoutError`; an explicit abort gives
 * `AbortError`. Matched by name rather than `instanceof DOMException` because
 * DOMException does not extend Error in every runtime.
 */
function isTimeoutError(error: unknown): boolean {
  const name = (error as { name?: unknown } | null)?.name
  return name === 'TimeoutError' || name === 'AbortError'
}

/**
 * Everything the transport needs that this package must not know how to get:
 * the base URL, and the per-request headers whose sources are the caller's
 * cookie jar and request context. `apps/web` owns all of it — the access token,
 * the onboarding proof cookies and the trusted-proxy client IP pair.
 */
export interface ApiTransport {
  /** Origin every generated path is appended to. */
  baseUrl: () => string
  /** Per-request headers the host resolves from its own request context. */
  headers?: (request: {
    path: string
    method: string
  }) => Record<string, string> | Promise<Record<string, string>>
}

let transport: ApiTransport | null = null

/**
 * Install the host's transport. Called once by the consuming application; a
 * generated function called before it throws rather than falling back to a
 * default, because a silent default here would mean an unauthenticated request
 * to the wrong origin.
 */
export function configureApiTransport(next: ApiTransport): void {
  transport = next
}

/** Test seam: drop the installed transport so a suite starts from a known state. */
export function resetApiTransport(): void {
  transport = null
}

function requireTransport(): ApiTransport {
  if (!transport) {
    throw new Error(
      'No API transport configured. Call configureApiTransport() before using the generated client.',
    )
  }
  return transport
}

/**
 * The signal every request runs under. The timeout is a ceiling, not a default:
 * orval hands every generated function a caller-supplied `RequestInit`, so
 * `init.signal ?? timeout` would let any call site that passes a signal for
 * cancellation drop the cap silently. `AbortSignal.any` keeps both — whichever
 * fires first wins.
 */
function requestSignal(callerSignal: AbortSignal | null | undefined): AbortSignal {
  const timeout = AbortSignal.timeout(REQUEST_TIMEOUT_MS)
  return callerSignal ? AbortSignal.any([callerSignal, timeout]) : timeout
}

/**
 * The mutator orval's fetch client calls, with orval's `(url, init)` signature:
 * one fetch under a timeout, the body read as text, JSON parsed defensively, and
 * a non-2xx turned into an `ApiError` carrying the contract's `code` when the
 * envelope parses.
 */
export async function apiFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
  const active = requireTransport()

  // The host's headers go on first so an explicit per-call header wins, which
  // is the precedence `apps/web` relies on for the onboarding proof cookies.
  const headers: Record<string, string> = {
    ...((await active.headers?.({ path, method: init.method ?? 'GET' })) ?? {}),
    ...normalizeHeaders(init.headers),
  }

  // The signal also covers the body read below: aborting after the headers
  // arrive errors the response stream, so a stalled body can't hang either.
  let res: Response
  let text: string
  try {
    res = await fetch(`${active.baseUrl()}${path}`, {
      ...init,
      headers,
      cache: 'no-store',
      signal: requestSignal(init.signal),
    })
    text = await res.text()
  } catch (error) {
    if (isTimeoutError(error)) {
      throw new ApiError(504, 'error', `API request timed out after ${REQUEST_TIMEOUT_MS}ms`)
    }
    throw error
  }

  let json: unknown = null
  try {
    json = text ? JSON.parse(text) : null
  } catch {
    // Body is not JSON (HTML error page, plain text from a proxy, etc.).
    // Fall through — error path uses res.statusText, success path returns null.
  }

  if (!res.ok) {
    const error = (
      json as { error?: { code?: string; message?: string; details?: unknown } } | null
    )?.error
    const code = apiErrorCodeSchema.safeParse(error?.code)
    throw new ApiError(
      res.status,
      code.success ? code.data : 'error',
      error?.message ?? res.statusText,
      error?.details,
    )
  }

  return json as T
}

function normalizeHeaders(headers: HeadersInit | undefined): Record<string, string> {
  if (!headers) return {}
  if (headers instanceof Headers) return Object.fromEntries(headers.entries())
  if (Array.isArray(headers)) return Object.fromEntries(headers)
  return { ...headers }
}
