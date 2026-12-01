/**
 * Compile-time smoke test for the five subpath exports slice 03 added to
 * `@finobo/api-contracts`. Nothing in `apps/web` consumes them yet — the live
 * backend is still Fastify behind the hand-written contracts in `src/`, and the
 * cutover is slice 12 — so without this file the new entry points are never
 * resolved from inside a Next.js app until the day the cutover depends on them.
 *
 * What it guards is resolution, not behaviour: that `moduleResolution: Bundler`
 * finds each subpath, that the shapes on the far side are the ones `apps/web`
 * will consume, and that the boundary lint accepts the imports. It earns that by
 * being an ordinary file under `src/` — a dot-prefixed name is excluded from
 * both this app's tsconfig `include` and ESLint's default scan, which is how an
 * ad-hoc probe can typecheck clean without ever having been read.
 *
 * Type-only on purpose: no runtime work, no route imports it, and `next build`
 * never reaches it.
 */
import type {
  ApiError,
  REQUEST_TIMEOUT_MS,
  configureApiTransport,
} from '@finobo/api-contracts/client'
import type { getHealth, HealthResponse } from '@finobo/api-contracts/generated/client'
import type { GetHealthResponse } from '@finobo/api-contracts/generated/zod'
import type { GET_HEALTH_ROUTE } from '@finobo/api-contracts/generated/routes'

/**
 * `overlays/` exports nothing yet: all three `.refine()` rules need DTOs slices
 * 09 and 10 have not ported. Resolving the entry point is the whole assertion.
 */
export type ContractOverlaysModule = typeof import('@finobo/api-contracts/overlays')

/** Fails to compile unless `Actual` is assignable to `Expected`. */
type Assert<Expected, Actual extends Expected> = Actual

export type ContractPipelineSurface = [
  // The generated call collapses onto today's `apiFetch<T>` shape — `Promise<T>`,
  // not `Promise<{ data, status, headers }>` — so the call sites keep their form.
  Assert<{ status: string }, Awaited<ReturnType<typeof getHealth>>>,
  // The generated Zod schema and the generated client describe the same body,
  // which is what lets a parse site sit in front of a typed call.
  Assert<HealthResponse, ReturnType<typeof GetHealthResponse.parse>>,
  // A plain string literal with no imports behind it — the reason `proxy.ts` can
  // take a route constant without pulling in the `server-only` client.
  Assert<'/health', typeof GET_HEALTH_ROUTE>,
  // The request ceiling is readable from here, so a route segment's
  // `maxDuration` can be kept above it.
  Assert<number, typeof REQUEST_TIMEOUT_MS>,
  // The host installs the transport; the package never guesses a base URL.
  Assert<(transport: { baseUrl: () => string }) => void, typeof configureApiTransport>,
  // The mutator's error type still carries the typed contract `code`.
  Assert<{ status: number; code: string }, ApiError>,
  Assert<object, ContractOverlaysModule>,
]
