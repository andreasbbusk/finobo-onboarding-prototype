# AGENTS.md — apps/web/src/routes

Router rules for the file routes in this folder.

<!-- intent-skills:start -->

## TanStack Intent — before editing this folder, run the matching load command

```yaml
tanstackIntent:
  - id: "@tanstack/router-core#router-core/auth-and-guards"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/router-core#router-core/auth-and-guards"
    for: "Route protection with beforeLoad, redirect()/throw redirect(), isRedirect helper, router context."
  - id: "@tanstack/router-core#router-core/data-loading"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/router-core#router-core/data-loading"
    for: "Route loader option, loaderDeps for cache keys, staleTime/gcTime/ defaultPreloadStaleTime SWR caching, pendingComponent/pendingMs/ pendingMinMs, errorComponent/onError/onCatch, beforeLoad, router context and createRootRouteWithContext DI pattern, router.invalidate, Await component, deferred data loading with unawaited promises."
  - id: "@tanstack/router-core#router-core/search-params"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/router-core#router-core/search-params"
    for: "validateSearch, search param validation with Zod/Valibot/ArkType adapters, fallback(), search middlewares (retainSearchParams, stripSearchParams), custom serialization (parseSearch, stringifySearch), search param inheritance, loaderDeps for cache keys, reading and writing search params."
```

<!-- intent-skills:end -->

---

## Router rules

- Use official TanStack file-route concepts. Pathless `_` layouts own chrome. `()` folders are organizational only and are **not** used here.
- Place directional/page chrome in **route files**, not a root layout wrapping `{children}` in a way that blocks nested enter/exit.
- There is no sign-in and no session guard. The onboarding steps are gated by the order the flow declares and by the API, which refuses a call without the phone-verified proof.
- Loaders and `beforeLoad` are isomorphic. Cookie/API work goes through `createServerFn` (see `features/onboarding/onboarding.functions.ts`). Routes must not import `~/lib/onboarding-proof` or other `@tanstack/react-start/server` modules.
- Do not name files `*.client.ts` or `*.server.ts` — Start's import-protection plugin denies those patterns across the isomorphic graph. Use `sentry-browser.ts` / `sentry-node.ts` instead.
- Loaders call `ensureQueryData`. Do not prefetch in a Next-style `HydrationBoundary`.
- `queryFn` goes through `createServerFn`. Client code never imports `apiFetch`.
- Never call `redirect()` / `throw redirect()` inside try/catch (it throws and would be swallowed).

Screens built in routes follow the worst-case UI check in [`../features/AGENTS.md`](../features/AGENTS.md#worst-case-ui-check).
