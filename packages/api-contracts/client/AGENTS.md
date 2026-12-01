# AGENTS.md — packages/api-contracts/client

Why the `apiFetch` mutator is hand-written and how its transport seam and timeout work.

**The mutator is hand-written on purpose.** `client/api-fetch.ts` is what orval
calls, so the generator writes the request line and never the error path —
`ApiError`, its typed `code` and the `'error'` fallback for an unparseable
envelope cannot be rewritten by a regeneration. This package cannot know where the
base URL, the access token, the onboarding proof cookies or the trusted-proxy client-IP
pair come from, so `configureApiTransport` is the seam the host fills: `apps/web` does it
from a request middleware in `src/start.ts` (`src/lib/api/configure-transport.ts`).

The caller's `AbortSignal` is composed with the timeout via `AbortSignal.any` rather
than replacing it. Orval hands every generated function a caller-supplied
`RequestInit`, so `init.signal ?? timeout` would let a call site that passes a signal
for cancellation drop the 20 s ceiling — and that ceiling is what keeps a stalled API
surfacing as a handled `ApiError` instead of a hung request.
