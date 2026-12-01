# The RLS scope

The security boundary the rest of [the data layer](data-layer.md) stands on, which is
why it has a page of its own. Rule 4 in [`apps/api/src/FinoboPlatform.Infrastructure/Persistence/AGENTS.md`](../../../apps/api/src/FinoboPlatform.Infrastructure/Persistence/AGENTS.md) is the
enforceable one-liner; what follows is why it holds and where it is easy to lose. The
five types named below are `Infrastructure/Persistence/Scopes/`.

Every unit of work runs inside exactly one `PlatformScope`: one transaction, one
role, one identity. Outside a scope the connected role — `finobo_app` locally and in the
harness, the API identity's own principal on Azure, carrying exactly the same two
memberships — owns nothing and inherits nothing, so Postgres answers
`42501 permission denied`.
Fail-closed by construction rather than by discipline. `finobo_app` reaches rows only
through the two roles below, and those two are named in the one policy per table that
grants the backend its reach — no role in the model holds `BYPASSRLS`, so there is no
connection from which the same mistake fails *open*. See
[the schema runner](schema-migrations.md) for the whole model.

| Factory | Role | Correct for |
| ------- | ---- | ----------- |
| `PlatformScopeFactory.ForUserAsync(authUserId, ct)` | `authenticated` | Everything acting as the signed-in person: their own `person` row, their consents, their onboarding recall. Every policy and the one column-level grant apply, and `auth.uid()` returns `authUserId` |
| `PlatformScopeFactory.ForBackendAsync(ct)` | `service_role` | The `SECURITY DEFINER` RPCs and the cross-user tables: the address cache, the auth flows, the service tokens. No claims are set, so `auth.uid()` is null here, deliberately |

Most repositories call `RunAsUserAsync` / `RunAsBackendAsync` — open the matching scope, run
the work, commit — so the triad has one name. Four production adapters open `ForUserAsync` /
`ForBackendAsync` directly instead: `PersonAccountLookup`, `PersonRevocationFloorReader` and
`PersonContactLookup` hold the scope across a read then a decision, and `PersonProvisioner`
does the same over a write. Tests hold the scope open the
same way.

Each of those two has an overload taking a log delegate and a client message, and that
overload is the default: it catches a database failure outside the scope and turns it into
the sanitized 500 through `DbFailure`. That catch is the innermost one, so a path that has
to see the raw failure — to translate a specific SQLSTATE, or to answer with something
other than a throw — takes the plain overload and writes its own catch around it. Those
paths are all of them:

| Path | Why it stays on the plain overload |
| ---- | ---------------------------------- |
| `PersonRepository.WritingAsUserAsync` | 42501 is the column-level UPDATE grant refusing a patched column, and becomes a 403 |
| `PersonRepository.AppendConsentAsync` | P0002 from `append_consent_event` is the caller having no person row, and becomes `null` |
| `CalculatorRepository.PersistRunAsync` | A refused persist is an outcome — the endpoint answers 200 with `persisted: false` — and is logged through `DbFailure.Log` rather than raised |
| `CalculatorRepository.FindPersonIdAsync` | The whole read is `PersonDirectory`'s, which fences in place, so there is nothing left here to catch |
| `EnrichmentCacheRepository.FindAsync` | A failed lookup is logged and answered `null`, which the caller reads as a cache miss |
| `EnrichmentCacheRepository.StoreAsync` | A failed write is logged and swallowed: caching an enrichment is best-effort |
| `OnboardingRepository`, all five methods | Its log line carries the saga step and the person id, and `SaveContactAsync` also turns P0002 into the 404 |

Every other repository call that goes through `RunAsUserAsync` / `RunAsBackendAsync` uses the
fenced overload, and `PlatformScopeFactoryExtensions` carries the rule.

The names differ so that a call site reaching for the privileged one is visible
in review and in grep — `ForBackend` rather than `ForAdmin`, because it is a
backend capability and not a human administrator. It matters most for
`append_consent_event`, the one RPC that must run as `authenticated`: the backend
policy grants `service_role` every row, so the wrong scope is not refused for being the
wrong scope — it raises `28000` from the function's own claims check, which points at
the caller's identity rather than at the choice that was actually wrong.

What the factory opens, per request, is a transaction, and what it sets inside it is what
a policy resolves against: a role, always, and — in `ForUserAsync` alone — the verified
claims in `request.jwt.claims` that `auth.uid()` reads. `ForBackendAsync` sets no claims
at all. The transaction is the carrier rather than one of the two: both are `SET LOCAL`,
so they end when it does. It is a type rather than static methods on `PlatformScope`
because opening a scope is asynchronous, so the container cannot construct the scope
itself. It is registered scoped, and the scope it hands out carries **the same
`PlatformDbContext` instance the container hands out** — so a collaborator resolved from
the same DI scope is inside this RLS scope too, without being passed anything.

The claims JSON is hand-built rather than serialised. It carries `sub` alone, which is what
`auth.uid()` reads, and a `Guid` renders as 36 characters drawn from `[0-9a-f-]`, so there is
nothing in it that could escape the JSON.

Three properties are worth knowing before changing any of it.

- **The role name is a compile-time constant.** `SET LOCAL ROLE` takes no
  parameter, so a role derived from a request would be string concatenation into
  the security boundary itself. The claims JSON *is* a parameter. EF Core's
  `EF1002` and `EF1003` fail the build on interpolation and concatenation at a
  direct `ExecuteSqlRawAsync` call — but only at that call site, so routing the
  same interpolation through a private helper that forwards a plain `string`
  would compile. `[ConstantExpected]` on the helper's `sql` parameter closes
  that: a non-constant argument is then `CA1857`, which this solution treats as
  an error.
- **Transaction-local, never session-level.** `set local role` and
  `set_config(…, is_local => true)` are undone by COMMIT. A session-level `SET` would
  survive the unit of work and stay on the physical connection for as long as the caller
  holds it. Npgsql resets the session when a connection goes back to the pool, so a test
  that borrows a fresh connection passes whether the setting was `LOCAL` or not, and
  `The_same_pooled_connection_is_back_to_failing_closed_after_a_scope` is evidence of the
  pool's reset, not of locality. Locality rests on the two tests that hold the connection
  open across the commit, `PlatformScopeTests.The_role_and_the_claims_roll_back_when_the_scope_commits`
  and `A_backend_scope_carries_no_identity_from_the_scope_before_it`. Holding one
  transaction open across the whole unit of work is also what makes the settings apply to
  an EF Core *read* at all: EF wraps only `SaveChanges` in a transaction of its own, so a
  bare `ToListAsync` would otherwise run after the role had rolled back.
- **Completion is explicit; disposal rolls back.** `CompleteAsync` commits;
  `DisposeAsync` rolls back unless it did, and is safe to call twice. The two
  mistakes are not symmetrical, which is why it is not the other way round: a
  forgotten `CompleteAsync` loses a write loudly and the first read-back catches
  it, whereas committing on dispose commits whatever a unit of work had already
  written when it threw — silently, which is the failure class the scope exists
  to remove. The rollback is issued rather than left to Npgsql's own dispose-time
  behaviour, so the contract is in `PlatformScope` rather than in the provider, and it
  is allowed to throw: swallowing a failed rollback would hide a connection that is no
  longer in the state the caller thinks it is.
- **`CompleteAsync` raises its completed flag *before* the await, and that ordering is
  what lets a commit failure reach the caller.** Once COMMIT has been issued the
  transaction is over whichever way the server answers, so there is nothing left for
  `DisposeAsync` to roll back — and a rollback attempted anyway throws
  `This NpgsqlTransaction has completed` from inside the `await using`, which
  *replaces* the `PostgresException` that says what actually went wrong. A deferred
  constraint, a `40001` serialization failure and a commit-time statement timeout all
  reach the caller through that path, so setting the flag after the await loses the
  diagnosis on every one of them.

`RequireScopeInterceptor` is a development tripwire, not the defence. It throws
when a command is not inside the scope's transaction and names the offending
SQL, so a forgotten scope reads as "you are outside a scope" instead of as a
broken policy.

Its predicate is transaction **identity**, not transaction presence, and that
distinction is the whole of it. Under the default
`AutoTransactionBehavior.WhenNeeded`, a `SaveChanges` that emits more than one
command opens a transaction of its own, which carries no role — so a tripwire
that only asked "is there a transaction" went quiet on exactly the
multi-statement writes that need the diagnosis (`save_onboarding_loans` writes
the loan, its person link and its mortgage detail). The scope's transaction is
therefore recorded on the context — `PlatformDbContext.Scope.cs` — and the
interceptor compares against it while staying a stateless singleton. A command
interceptor rather than an `IDbConnectionInterceptor`, because the connection
hook fires per *physical* open and may not fire at all on a connection handed
back out of the pool. All six executing hooks are overridden so that no *kind* of
command escapes: a `SaveChanges` arrives as a non-query, a scalar as a scalar, and a
synchronous call site — the kind that slips in unnoticed — through the sync trio. That
is coverage of the hook set, and it is the easy half; the predicate above is the hard
one.

## Two ways the tripwire's blind spot can be reopened

Both are in the teardown paths, and both are why the context's record of the scope
transaction is cleared **before** the transaction is disposed rather than after.

**Npgsql reuses the same `NpgsqlTransaction` instance for the next transaction on a
connection.** So a record left behind by a dispose that itself threw can become
reference-equal to a later role-less EF batch transaction — at which point the
interceptor's identity check passes for a command carrying no role, which is exactly the
case the check exists to catch. Clearing first, in a `finally`, is what makes a throwing
dispose harmless. It applies in two places: `PlatformScope.DisposeAsync`, and the
failure path in `PlatformScopeFactory`.

**A half-entered scope must never be handed out.** If the role statement fails after the
transaction has opened, the unit of work would run as `finobo_app` and its first query
would fail with `42501` — which reads as a broken policy rather than as the scope entry
that actually failed. The factory therefore disposes the transaction and rethrows rather
than returning a scope.

## Arming it is the host's choice, not Infrastructure's

`ScopeTripwire.Armed` is wired in for the **Development** environment only, and
for the tests that ask for it explicitly. Everything else — Staging included —
gets `Disarmed`, because every non-Development environment is a rehearsal for
production and should show the same bare `42501` production will. That answer
also covers paths EF Core never sees.

It is an **explicit argument** rather than an environment lookup inside Infrastructure,
so the decision is visible at the call site in `PlatformDatabaseStartup` — which matters
because it decides whether a developer sees a named SQL statement or a bare `42501`.

Every repository whose port lives in `Core` opens its scope through one of the two
factories, most through `RunAsUserAsync` or `RunAsBackendAsync` and a handful directly
(above), picking its role from the table above. That is why they are registered with
persistence rather than with the modules that own their ports — see
[the data layer](data-layer.md). `docs/api/modules/address.md` works one of them through
end to end.
