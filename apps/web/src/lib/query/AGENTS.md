# AGENTS.md — apps/web/src/lib/query

Rules for TanStack Query usage and the QueryClient.

## TanStack Query Rules

- Loaders `ensureQueryData`; client components subscribe with `useSuspenseQuery`.
- A query's `queryFn` calls a server fn (which calls the API) — components never call `apiFetch` directly.
- Create the `QueryClient` in `getRouter()` and provide it from `__root`. Do not add a second provider.
