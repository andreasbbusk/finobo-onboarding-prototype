# AGENTS.md — apps/web/src/features

Server function rules, the worst-case UI check and multi-step feature composition for the feature folders.

<!-- intent-skills:start -->

## TanStack Intent — before editing this folder, run the matching load command

```yaml
tanstackIntent:
  - id: "@tanstack/start-client-core#start-core/execution-model"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/start-client-core#start-core/execution-model"
    for: "Isomorphic-by-default principle, environment boundary functions (createServerFn, createServerOnlyFn, createClientOnlyFn, createIsomorphicFn), ClientOnly component, useHydrated hook, import protection, dead code elimination, environment variable safety (VITE_ prefix, process.env)."
  - id: "@tanstack/start-client-core#start-core/middleware"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/start-client-core#start-core/middleware"
    for: "createMiddleware, request middleware (.server only), server function middleware (.client + .server), context passing via next({ context }), sendContext for client-server transfer, global middleware via createStart in src/start.ts, middleware factories, method order enforcement, fetch override precedence."
  - id: "@tanstack/start-client-core#start-core/server-functions"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/start-client-core#start-core/server-functions"
    for: "createServerFn (GET/POST), validator (Zod or function), useServerFn hook, server context utilities (getRequest, getRequestHeader, setResponseHeader, setResponseStatus), error handling (throw errors, redirect, notFound), streaming, FormData handling, file organization (.functions.ts, .server.ts)."
  - id: "@tanstack/start-client-core#start-core/server-routes"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/start-client-core#start-core/server-routes"
    for: "Server-side API endpoints using the server property on createFileRoute, HTTP method handlers (GET, POST, PUT, DELETE), createHandlers for per-handler middleware, handler context (request, params, context), request body parsing, response helpers, file naming for API routes."
  - id: "@tanstack/start-server-core#start-server-core"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/start-server-core#start-server-core"
    for: "Server-side runtime for TanStack Start: createStartHandler, request/response utilities (getRequest, setResponseHeader, setCookie, getCookie, useSession), three-phase request handling, AsyncLocalStorage context."
```

<!-- intent-skills:end -->

---

## Architecture lint

Enforced by ESLint (`apps/web/eslint.config.mjs`): server-function placement, a type-only client in components, feature isolation.

---

## Server function rules

- Authenticated server fns call `await verifySession()` as the **first statement**.
- **Pre-auth onboarding exception:** onboarding server fns do **not** call `verifySession()`. The API calls that need phone proof get the signed proof cookies forwarded by the transport (`configure-transport.ts`); authorization lives in the API.
- Validate input with the relevant `@finobo/api-contracts` request schema (via `.validator()`).
- **Error handling:** never return a raw/hardcoded string as the error. Return a stable code via `ActionResult<T>` and resolve copy with Paraglide at render time.

---

## Worst-case UI check

A PR that adds a screen or reworks one runs the [`break-ui`](../../../../.agents/skills/break-ui/SKILL.md)
skill on it before review and puts the "What broke" table in the PR description. Copy-only or
spacing-only changes skip it.

How it applies here:

- **Worst-case values come from this product.** That means the largest kroner amount the contract
  accepts, Danish compound words that don't wrap (`Låneomlægningsberegner`), names with æ, ø and å,
  the English text where it runs longer than the Danish, and a count of exactly 1. Take limits from
  `@finobo/api-contracts`, not from guesses.
- **Swap the data where it enters the screen**: the stub endpoint, the query mock or the props. The
  `?data=worst` toggle is dev-only (`import.meta.env.DEV`) and never ships. Commit the fixes; leave
  the fixture and the toggle out of the PR.
- **Shared components are tested in Storybook.** When a break is in `@finobo/ui`, the fixture becomes a
  `WorstCase` story (see `apps/storybook/AGENTS.md`) and the fix lands in `packages/ui`.

---

### Multi-step features (composition)

For wizard-style flows, prefer **explicit step components** in `components/steps/` and **terminal variants** in their own folder (e.g. `components/result/`). The route entry composes shell + step; the shell does not own step logic. Server boundaries stay at `[feature].functions.ts`; client state in `[feature].store.ts`.
