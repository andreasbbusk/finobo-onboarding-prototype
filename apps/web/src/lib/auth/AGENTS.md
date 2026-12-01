# AGENTS.md — apps/web/src/lib/auth

Rules for sessions, cookies and token refresh.

## Authentication Rules

- Sessions live in **httpOnly cookies** (`finobo_at`, `finobo_rt`) set only in server fns / server routes / refresh middleware. **Never** store tokens in localStorage/sessionStorage or expose them to client JS.
- `verifySession()` validates via `GET /auth/me`, which needs a session; a confirmed phone is not required. It redirects to `/login` on 401, 429 and 502, and rethrows anything else.
- Token refresh is automatic in request middleware — do not duplicate refresh logic in server fns or components.
