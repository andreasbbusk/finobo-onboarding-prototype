# Service tokens

The machine credential behind `.RequireServiceToken(purpose)`: a high-entropy secret whose
SHA-256 lives in `platform.service_token`, checked against the database on every request, and
minted and revoked from a CLI that is deliberately not an HTTP endpoint. No endpoint declares
a purpose today, so the probe-host tests under `ContractTests/ServiceTokens/` are the scheme's
only coverage. The runbook, with the commands, a rotation and a leak response, is
[`docs/service-tokens.md`](../../service-tokens.md).

```mermaid
flowchart TD
    subgraph api["The API container"]
        Guard(("A route that<br/>declared a purpose")) --> Verify["ServiceTokenVerifier"]
        Verify --> VStore["IServiceTokenVerificationStore<br/>find by hash, stamp last_used_at"]
    end

    subgraph cli["FinoboPlatform.Tools, the CLI"]
        Cmd(("create, revoke, list")) --> Admin["ServiceTokenAdministration"]
        Admin --> AStore["IServiceTokenAdministrationStore<br/>insert, revoke, list active"]
    end

    VStore --> Repo["ServiceTokenRepository<br/>one privileged scope per call"]
    AStore --> Repo
    Repo --> Table[("platform.service_token<br/>backend policy only,<br/>nothing for authenticated")]
```

One class implements both store interfaces. Which container binds which is the security
design of the feature. `AddPlatformPersistence`, which the web host calls, registers
`IServiceTokenVerificationStore` and nothing else. `AddServiceTokenAdministration` is a
separate call that only `FinoboPlatform.Tools` and its tests make. An endpoint that resolved a
service-token store would get a surface with no insert and no revoke on it, and
`ServiceTokenAdministration` cannot be resolved from the API at all.

## Every refusal is the same 401

The request presents `Authorization: Bearer <secret>`. The secret is hashed, and Postgres is
asked for the active row carrying that hash for the endpoint's purpose.

- **Nothing is compared byte by byte**, so there is nothing for a timing side channel to
  observe. `SecretComparer` exists for the trusted-proxy secret, which has no such lookup.
- **A lookup that fails is a refusal**, because the database is the only authority and there
  is no environment-variable fallback. That is the trade for a revoke taking effect on the
  caller's next request.
- **An unknown, revoked, expired or wrong-purpose secret, and a database that could not be
  reached, all answer the same bare 401**, so the scheme cannot be used as an oracle. The one
  exception is a cancellation the caller asked for, which propagates: the caller withdrew the
  question.
- **The ticket carries an identity with no claims**, so nothing downstream can mistake a
  machine caller for a person, and an endpoint that read `Caller` gets the null object's 401.

`ServiceTokenVerifier` applies the expiry, not the SQL: the query filters on purpose, hash
and `revoked_at is null` and returns the row with its expiry. That keeps the clock in one
place and substitutable in a test. `token_hash` is unique, so the lookup is a
`SingleOrDefault`, and a second row would be a broken invariant worth failing on.

## `last_used_at` is awaited, not fire-and-forget

A floating task is lost when its replica stops, and Container Apps stops the replica whenever a
deploy replaces it; dev also scales to zero. A `last_used_at` nobody can trust is worse than none,
because the runbook's rotation step reads it to decide whether a caller has moved to the new token
before the old one is revoked. The extra round trip is acceptable on a low-volume
machine-to-machine route. A stamp that fails logs a warning and never blocks authentication,
because the token was already verified.

## The store and the CLI

Every method on `ServiceTokenRepository` opens its own privileged scope (`ForBackendAsync`),
where the rest of that layer leaves the scope to its caller. The table has no grant or policy
for `authenticated`, so there is no user scope it could run in, and the guard runs before a
request has a unit of work. The trap that follows: a caller that already holds a scope cannot
call these,
because a second transaction on the same context is refused ([`rls-scope.md`](../reference/rls-scope.md)).

A revoke carries a `revoked_at is null` predicate, so a second revoke updates no rows instead
of restamping a dead token. The store answers `false`, and `ServiceTokenAdministration` turns
that into `ServiceTokenNotFoundException`. It is its own type so the CLI can tell it from an
unreachable database, and during a leak response the two mean opposite things: the
compromised token is still live under another id, or nothing was attempted. A mistyped `--id`
never prints "Revoked".

`FinoboPlatform.Tools` is argument parsing and printing over `ServiceTokenAdministration`. It
prints a failure's message, prefixed with the command that provoked it, and never the stack:
every failure that reaches it is one an operator acts on.

| CLI rule | Why |
| -------- | --- |
| `--expires` is parsed here, and an offset-less value is UTC | the default parse attaches the machine's zone, so `2026-12-31T23:00:00` on a Danish laptop would expire an hour early |
| `--purpose` is required on `create` and `list` | a default would mint into, or list, the wrong integration during a rotation |
| the scope tripwire is armed (`ScopeTripwire.Armed`) | a CLI has no request to lose, so a forgotten scope should fail loudly instead of as a bare `42501` |

## Worth knowing

- **One SHA-256, not a password KDF.** The secrets are 256-bit random values, so bcrypt or
  argon2 would add latency on the guard's hot path and nothing against brute force.
- **A service-token route needs a rate-limit policy.** The scheme queries the database on
  every request, so without one an unauthenticated flood buys a privileged query per attempt.
  The limiter runs ahead of the guards; no route declares a purpose yet, so this binds the
  first one that does.
- **The purpose is a stored string, not an enum name.** `ServiceTokenPurposes.WireValue` gives
  the value the `purpose` column holds, `service_token_purpose_chk` enumerates and `--purpose`
  takes. A member the constraint rejects fails a mint at SQLSTATE `23514`, and
  `ServiceTokenPurposeTests` fails first when the two drift.
- **`hubspot_sync` has no caller and is kept on purpose (N9).**
  `ServiceTokenPurposeTests.Carries_the_one_purpose_the_check_constraint_allows` holds it, so a
  tidy-up that drops it fails before it reaches a migration. With one purpose, the
  cross-purpose refusal cannot be tested.
