# AGENTS.md — apps/web/src/lib/api

Rules for the API client (`apiFetch`) and transport.

## API Client Rules

- Use `apiFetch<T>(route, options)` from `@finobo/api-contracts/client`. Routes come from contract constants, never hard-coded strings.
- `apiFetch` is server-only. Never import it from a client component — call it from a server fn.
- The transport (`configure-transport.ts`) attaches the proof cookies, the proxy headers and the analytics ids; no call carries a bearer token.
- On non-2xx it throws `ApiError` (`.status`, `.code`, `.message`).
