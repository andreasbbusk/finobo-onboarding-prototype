# Service tokens (rotation runbook)

## What they are

Service tokens are the bearer secrets that authenticate **trusted machine
callers**. No route requires one: the only purpose, `hubspot_sync`, is carried
with no caller (N9), so the guard is exercised only through the probe host in
`apps/api/tests/FinoboPlatform.ContractTests/ServiceTokens/`. They are
database-backed rather than a static env var, which is what makes the database
the **only** authority: nothing authenticates out-of-band, a revoke takes effect
on the next request with no restart or deploy, and if the database is
unreachable no service token verifies and a service-token route returns 401.

- Stored as **SHA-256 hashes** in `platform.service_token`, which has no grant or
  policy for `authenticated`, so only the backend roles reach it. The
  plaintext exists exactly once: on the screen when you mint it. It is never
  persisted and cannot be recovered.
- Tagged by a `purpose` (`hubspot_sync`) so a token for one integration can never
  authenticate another. Routes are guarded with `.RequireServiceToken(purpose)`.
- A token is accepted while it is non-revoked and non-expired. Revocation takes
  effect on the caller's **next request** — no restart, no deploy.
- Every accepted request stamps `last_used_at`, so `list` shows which tokens are
  in traffic — that is how you confirm a cutover before revoking the token it
  replaced.

The guard, the scheme and the tables: [`docs/api/shared/service-tokens.md`](api/shared/service-tokens.md).

## The CLI

Minting, listing, and revoking is done from the command line — **deliberately
not an HTTP endpoint**, so the token lifecycle is never part of the API's attack
surface. `apps/api/tools/FinoboPlatform.Tools`, run from `apps/api`:

```bash
dotnet run --project tools/FinoboPlatform.Tools -- create --purpose hubspot_sync --name hubspot-prod
dotnet run --project tools/FinoboPlatform.Tools -- list   --purpose hubspot_sync
dotnet run --project tools/FinoboPlatform.Tools -- revoke --id <uuid>
```

`create` also accepts `--expires <iso8601>` for an optional hard expiry, and a
revoke that matched nothing is an **error** — a typo'd `--id` never prints a
"Revoked" confirmation.

> **Which database does this hit?** The CLI reads a Postgres connection string
> from `ConnectionStrings__Platform`, or from `FINOBO_PLATFORM_DB`, and connects
> as the login that string names. Normally that is your **local** database. A
> hosted one takes an Entra login with an access token as the password
> ([database access](setup/database-access.md)), and the CLI fetches no token of
> its own. Double-check `list` against the environment you expect before revoking
> anything.

## Routine rotation (zero downtime)

Both tokens stay valid during the overlap window, so the caller never sees a
failed request:

```bash
# From apps/api. 1. Mint the replacement — the plaintext is printed ONCE, copy it now
dotnet run --project tools/FinoboPlatform.Tools -- create --purpose hubspot_sync --name hubspot-prod-2026-07

# 2. Paste the new plaintext into the caller's stored secret

# 3. Confirm the caller moved over, then kill the old one. In `list`, the new
#    token's last_used_at should be advancing and the old one's frozen.
dotnet run --project tools/FinoboPlatform.Tools -- list   --purpose hubspot_sync
dotnet run --project tools/FinoboPlatform.Tools -- revoke --id <old-uuid>
```

If the old token's `last_used_at` is still moving, something is _also_ still
sending it — find that caller before revoking, or you take it down.

## Leaked token

Same steps, opposite order — **revoke first**, then mint and reconfigure the
caller. The integration is down for the few minutes in between, by design: a
leaked token must stop working before anything else happens.

```bash
# From apps/api.
dotnet run --project tools/FinoboPlatform.Tools -- list   --purpose hubspot_sync  # the compromised id
dotnet run --project tools/FinoboPlatform.Tools -- revoke --id <uuid>             # dead next request
dotnet run --project tools/FinoboPlatform.Tools -- create --purpose hubspot_sync --name hubspot-prod-rotated
# → update the caller with the new plaintext
```

## Local development

The schema runner's `--seed` inserts a `local-dev` token for `hubspot_sync` whose
plaintext is `test-service-token`, so a token exists after `pnpm dev:reset` with no
minting. No route requires one, so it authenticates nothing.

## Adding a new purpose

A purpose is declared in two places — keep them in sync (one PR):

1. The `service_token_purpose_chk` check constraint
   (`apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/` — a new script to alter it).
2. The `ServiceTokenPurpose` enum in
   `apps/api/src/FinoboPlatform.Core/ServiceTokens/ServiceTokenPurpose.cs`. The CLI
   derives its `--purpose` list from this enum, so it needs no separate edit.

Then guard the route — do not write a bespoke guard — and give it a rate-limit
policy. The guard verifies against the database on every request, so without a
limit an unauthenticated flood buys a service-role query per attempt, and the
limiter runs ahead of the lookup.

- `.RequireServiceToken(ServiceTokenPurpose.<Purpose>)` plus
  `.RequireRateLimiting(RateLimits.<Policy>.Name)` on the endpoint. The guard is
  endpoint metadata rather than a filter, which is what keeps 401 ahead of 400 —
  [`docs/api/shared/auth-guards.md`](api/shared/auth-guards.md)
  has the mechanism, and
  [`docs/api/shared/rate-limiting.md`](api/shared/rate-limiting.md)
  the policies.

