# AGENTS.md — apps/web/src/lib/api

Rules for the API client (`apiFetch`) and transport.

## API Client Rules

- Use `apiFetch<T>(route, options)` from `@finobo/api-contracts/client`. Routes come from contract constants, never hard-coded strings.
- `apiFetch` is server-only. Never import it from a client component — call it from a server fn.
- It reads the access token from the cookie (or the same-request ALS override); pass `{ auth: false }` for unauthenticated endpoints.
- On non-2xx it throws `ApiError` (`.status`, `.code`, `.message`).
