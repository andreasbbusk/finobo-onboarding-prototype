# AGENTS.md — apps/web/src/routes

Router rules for the file routes in this folder.

<!-- intent-skills:start -->

## TanStack Intent — before editing this folder, run the matching load command

```yaml
tanstackIntent:
  - id: "@tanstack/router-core#router-core/auth-and-guards"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/router-core#router-core/auth-and-guards"
    for: "Route protection with beforeLoad, redirect()/throw redirect(), isRedirect helper, authenticated layout routes (_authenticated), non-redirect auth (inline login), RBAC with roles and permissions, auth provider integration (Auth0, Clerk, Supabase), router context for auth state."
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

- Use official TanStack file-route concepts. Pathless `_` layouts own chrome and guards. `()` folders are organizational only and are **not** used here.
- Place directional/page chrome in **route files**, not a root layout wrapping `{children}` in a way that blocks nested enter/exit.
- Double auth: `beforeLoad` on `_app` **and** every authenticated server fn. There is no `_session` layout any more: its only child was the set-password page, and the password reset that used to land a customer there is now two steps on `/forgot-password` with no session at all.
- Loaders and `beforeLoad` are isomorphic. Cookie/API work goes through `createServerFn` (see `session-guards.functions.ts`). Routes must not import `~/lib/auth/session` or other `@tanstack/react-start/server` modules.
- Do not name files `*.client.ts` or `*.server.ts` — Start's import-protection plugin denies those patterns across the isomorphic graph. Use `sentry-browser.ts` / `sentry-node.ts` instead.
- Loaders call `ensureQueryData`. Do not prefetch in a Next-style `HydrationBoundary`.
- `queryFn` goes through `createServerFn`. Client code never imports `apiFetch`.
- Never call `redirect()` / `throw redirect()` inside try/catch (it throws and would be swallowed).

Screens built in routes follow the worst-case UI check in [`../features/AGENTS.md`](../features/AGENTS.md#worst-case-ui-check).
